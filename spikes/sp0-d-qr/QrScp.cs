using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.Logging;

namespace CloudVNA.Spike.Sp0D;

internal sealed class ServerOptions
{
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 11112;
    public string FixturesDir { get; init; } = "";
    public string LogFile { get; init; } = "";
    public bool RequireUserIdentity { get; init; }
    public string CalledAe { get; init; } = "CVNA_QR_SCP";
}

internal static class QrRuntime
{
    public static ServerOptions Options { get; private set; } = new();
    public static BindingsFile Bindings { get; private set; } = new();
    public static IdentityPolicy Policy { get; private set; } = new();
    public static List<QrStudy> Studies { get; private set; } = new();
    public static Sp0dTlsAcceptor? TlsAcceptor { get; private set; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static void Initialize(ServerOptions options, Sp0dTlsAcceptor tlsAcceptor)
    {
        Options = options;
        TlsAcceptor = tlsAcceptor;
        var fixtures = options.FixturesDir;
        Bindings = JsonSerializer.Deserialize<BindingsFile>(File.ReadAllText(Path.Combine(fixtures, "bindings.json")), JsonOptions) ?? new BindingsFile();
        Policy = JsonSerializer.Deserialize<IdentityPolicy>(File.ReadAllText(Path.Combine(fixtures, "user-identity-policy.json")), JsonOptions) ?? new IdentityPolicy();
        Studies = QrFixtures.Build();
    }
}

internal sealed class Sp0dScp : DicomService, IDicomServiceProvider, IDicomCEchoProvider, IDicomCFindProvider, IDicomCGetProvider
{
    private readonly INetworkStream _networkStream;
    private TlsConnectionRecord? _tlsRecord;
    private int _cStoreResponses;
    private int _cStoreSuccesses;

    public Sp0dScp(INetworkStream stream, Encoding fallbackEncoding, ILogger log, DicomServiceDependencies dependencies)
        : base(stream, fallbackEncoding, log, dependencies)
    {
        _networkStream = stream;
    }

    private TlsConnectionRecord? ResolveTlsRecord()
    {
        if (_tlsRecord is not null)
        {
            return _tlsRecord;
        }

        var acceptor = QrRuntime.TlsAcceptor;
        if (acceptor is not null)
        {
            _tlsRecord = acceptor.Find(_networkStream.RemotePort);
        }

        if (_tlsRecord is null && _networkStream.AsStream() is System.Net.Security.SslStream ssl &&
            ssl.RemoteCertificate is not null)
        {
            var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(ssl.RemoteCertificate);
            _tlsRecord = new TlsConnectionRecord
            {
                RemoteAddress = _networkStream.RemoteHost,
                RemotePort = _networkStream.RemotePort,
                Protocol = ssl.SslProtocol.ToString(),
                Cipher = ssl.NegotiatedCipherSuite.ToString(),
                ClientCertFingerprintSha256 = Sp0dTlsAcceptor.CertFingerprint(cert),
                ClientCertSubject = cert.Subject,
                ClientCertTrusted = true,
                Outcome = "handshake-success",
            };
        }

        return _tlsRecord;
    }

    public async Task OnReceiveAssociationRequestAsync(DicomAssociation association)
    {
        var tls = ResolveTlsRecord();
        var ui = association.UserIdentityNegotiation;
        var uiType = ui?.UserIdentityType?.ToString() ?? "none";
        var primaryHash = HashPrefix(ui?.PrimaryField);
        var secondaryPresent = !string.IsNullOrEmpty(ui?.SecondaryField);
        var secondaryHash = HashPrefix(ui?.SecondaryField);

        var observed = new Dictionary<string, object?>
        {
            ["callingAe"] = association.CallingAE,
            ["calledAe"] = association.CalledAE,
            ["remoteHost"] = _networkStream.RemoteHost,
            ["remotePort"] = _networkStream.RemotePort,
            ["tlsProtocol"] = tls?.Protocol ?? "none",
            ["tlsCipher"] = tls?.Cipher ?? "none",
            ["tlsHandshakeId"] = tls?.HandshakeId ?? "none",
            ["clientCertFingerprintSha256"] = tls?.ClientCertFingerprintSha256 ?? "",
            ["clientCertSubject"] = tls?.ClientCertSubject ?? "",
            ["clientCertTrusted"] = tls?.ClientCertTrusted ?? false,
            ["userIdentityPresent"] = ui is not null,
            ["userIdentityType"] = uiType,
            ["positiveResponseRequested"] = ui?.PositiveResponseRequested ?? false,
            ["primaryPresent"] = !string.IsNullOrEmpty(ui?.PrimaryField),
            ["primaryLength"] = ui?.PrimaryField?.Length ?? 0,
            ["primarySha256Prefix"] = primaryHash,
            ["secondaryPresent"] = secondaryPresent,
            ["secondaryLength"] = ui?.SecondaryField?.Length ?? 0,
            ["secondarySha256Prefix"] = secondaryHash,
        };
        Sp0dLog.Write("server-qr", "association_rq_observed", observed);

        if (tls is null || !tls.ClientCertTrusted)
        {
            await RejectAsync("tls-client-certificate-missing", observed);
            return;
        }

        if (!string.Equals(association.CalledAE, QrRuntime.Options.CalledAe, StringComparison.Ordinal))
        {
            await RejectAsync("called-ae-mismatch", observed);
            return;
        }

        var binding = QrRuntime.Bindings.Bindings.FirstOrDefault(b =>
            b.Enabled && string.Equals(b.CertSha256, tls.ClientCertFingerprintSha256, StringComparison.OrdinalIgnoreCase));
        observed["bindingFound"] = binding is not null;
        observed["bindingPrincipal"] = binding?.PrincipalId;
        observed["bindingTenant"] = binding?.TenantId;
        observed["bindingCallingAe"] = binding?.CallingAe;
        observed["bindingAeMatch"] = binding is not null && string.Equals(binding.CallingAe, association.CallingAE, StringComparison.Ordinal);
        if (binding is null)
        {
            await RejectAsync("client-cert-not-bound", observed);
            return;
        }

        if (!string.Equals(binding.CallingAe, association.CallingAE, StringComparison.Ordinal))
        {
            await RejectAsync("calling-ae-binding-mismatch", observed);
            return;
        }

        var identityDecision = EvaluateUserIdentity(ui, observed);
        observed["identityDecision"] = identityDecision.Accepted ? "accept" : "reject";
        observed["identityReason"] = identityDecision.Reason;
        observed["identityPrincipal"] = identityDecision.Principal;
        observed["identityMode"] = identityDecision.Mode;

        if (!identityDecision.Accepted)
        {
            await RejectAsync(identityDecision.Reason, observed);
            return;
        }

        if (ui is not null)
        {
            if (ui.PositiveResponseRequested)
            {
                ui.ServerResponse = string.Empty;
            }
            else
            {
                ui.ServerResponse = string.Empty;
            }
        }

        var acceptedPcs = new List<object>();
        var anyAccepted = false;
        foreach (var pc in association.PresentationContexts)
        {
            var uid = pc.AbstractSyntax.UID;
            var supported = uid == DicomUID.Verification.UID
                || uid == DicomUID.StudyRootQueryRetrieveInformationModelFind.UID
                || uid == DicomUID.PatientRootQueryRetrieveInformationModelFind.UID
                || uid == DicomUID.StudyRootQueryRetrieveInformationModelGet.UID
                || uid == DicomUID.PatientRootQueryRetrieveInformationModelGet.UID
                || uid == DicomUID.CTImageStorage.UID
                || uid == DicomUID.MRImageStorage.UID;
            if (!supported)
            {
                pc.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
                continue;
            }

            bool ok;
            if (uid == DicomUID.CTImageStorage.UID || uid == DicomUID.MRImageStorage.UID)
            {
                ok = pc.AcceptTransferSyntaxes(
                    DicomTransferSyntax.ExplicitVRLittleEndian,
                    DicomTransferSyntax.ImplicitVRLittleEndian);
            }
            else
            {
                ok = pc.AcceptTransferSyntaxes(
                    DicomTransferSyntax.ImplicitVRLittleEndian,
                    DicomTransferSyntax.ExplicitVRLittleEndian);
            }

            if (!ok)
            {
                pc.SetResult(DicomPresentationContextResult.RejectTransferSyntaxesNotSupported);
            }
            else
            {
                anyAccepted = true;
            }

            acceptedPcs.Add(new
            {
                id = pc.ID,
                abstractSyntax = uid,
                result = pc.Result.ToString(),
                acceptedTransferSyntax = pc.AcceptedTransferSyntax?.UID.UID,
                userRole = pc.UserRole,
                providerRole = pc.ProviderRole,
            });
        }

        if (!anyAccepted)
        {
            await RejectAsync("no-supported-presentation-context", observed);
            return;
        }

        Sp0dLog.Write("server-qr", "association_accepted", new
        {
            callingAe = association.CallingAE,
            calledAe = association.CalledAE,
            principalId = binding.PrincipalId,
            tenantId = binding.TenantId,
            identityMode = identityDecision.Mode,
            identityType = uiType,
            identityReason = identityDecision.Reason,
            identityPrincipal = identityDecision.Principal,
            serverResponseSet = ui is not null,
            presentationContexts = acceptedPcs,
        });
        await SendAssociationAcceptAsync(association);
    }

    private static string HashPrefix(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "none";
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];
    }

    private sealed record IdentityDecision(bool Accepted, string Mode, string Reason, string? Principal);

    private static IdentityDecision EvaluateUserIdentity(DicomUserIdentityNegotiation? ui, Dictionary<string, object?> observed)
    {
        if (ui is null || ui.UserIdentityType is null)
        {
            if (QrRuntime.Options.RequireUserIdentity)
            {
                return new IdentityDecision(false, "none", "user-identity-required", null);
            }

            return QrRuntime.Policy.AllowDeviceCertOnly
                ? new IdentityDecision(true, "device-cert", "device-cert-only", null)
                : new IdentityDecision(false, "device-cert", "device-cert-only-not-allowed", null);
        }

        var typeName = ui.UserIdentityType.Value.ToString();
        var allowedType = QrRuntime.Policy.AllowedIdentityTypes.Contains(typeName, StringComparer.Ordinal);
        observed["identityTypeAllowedByPolicy"] = allowedType;

        if (!allowedType)
        {
            return new IdentityDecision(false, "user-identity", "user-identity-type-not-allowed", null);
        }

        switch (ui.UserIdentityType.Value)
        {
            case DicomUserIdentityType.Username:
                return new IdentityDecision(false, "user-identity", "username-only-not-sufficient", null);
            case DicomUserIdentityType.UsernameAndPasscode:
            {
                foreach (var user in QrRuntime.Policy.Users)
                {
                    if (FixedEquals(user.Username, ui.PrimaryField ?? "") &&
                        FixedEquals(user.Passcode, ui.SecondaryField ?? ""))
                    {
                        return new IdentityDecision(true, "user-identity", "username-passcode-valid", user.Username);
                    }
                }
                return new IdentityDecision(false, "user-identity", "username-passcode-invalid", null);
            }
            case DicomUserIdentityType.Kerberos:
                return new IdentityDecision(false, "user-identity", "kerberos-validation-not-implemented-in-sp0d", null);
            case DicomUserIdentityType.Saml:
                return new IdentityDecision(false, "user-identity", "saml-validation-not-implemented-in-sp0d", null);
            case DicomUserIdentityType.Jwt:
            {
                var jwt = ValidateJwt(ui.PrimaryField ?? "", QrRuntime.Policy.Jwt, out var reason);
                return jwt is not null
                    ? new IdentityDecision(true, "user-identity", "jwt-hmac-valid", jwt)
                    : new IdentityDecision(false, "user-identity", reason, null);
            }
            default:
                return new IdentityDecision(false, "user-identity", "unknown-user-identity-type", null);
        }
    }

    private static bool FixedEquals(string left, string right)
    {
        var l = Encoding.UTF8.GetBytes(left);
        var r = Encoding.UTF8.GetBytes(right);
        return l.Length == r.Length && CryptographicOperations.FixedTimeEquals(l, r);
    }

    private static string? ValidateJwt(string token, JwtPolicy policy, out string reason)
    {
        reason = "jwt-invalid";
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            reason = "jwt-malformed";
            return null;
        }

        byte[] key;
        try
        {
            key = Convert.FromHexString(policy.HmacKeyHex);
        }
        catch
        {
            reason = "jwt-server-key-invalid";
            return null;
        }

        var signingInput = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        var expected = HMACSHA256.HashData(key, signingInput);
        byte[] actual;
        try
        {
            actual = Base64UrlDecode(parts[2]);
        }
        catch
        {
            reason = "jwt-signature-malformed";
            return null;
        }
        if (actual.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(actual, expected))
        {
            reason = "jwt-signature-invalid";
            return null;
        }

        try
        {
            using var header = JsonDocument.Parse(Base64UrlDecode(parts[0]));
            if (header.RootElement.TryGetProperty("alg", out var alg) && alg.GetString() != "HS256")
            {
                reason = "jwt-alg-not-hs256";
                return null;
            }

            using var payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
            var root = payload.RootElement;
            if (!root.TryGetProperty("iss", out var iss) || iss.GetString() != policy.Issuer)
            {
                reason = "jwt-issuer-mismatch";
                return null;
            }

            if (!root.TryGetProperty("aud", out var aud) || aud.ValueKind != JsonValueKind.String || aud.GetString() != policy.Audience)
            {
                reason = "jwt-audience-mismatch";
                return null;
            }

            if (!root.TryGetProperty("sub", out var sub) || sub.GetString() != policy.Subject)
            {
                reason = "jwt-subject-mismatch";
                return null;
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!root.TryGetProperty("exp", out var exp) || exp.GetInt64() + policy.ClockSkewSeconds < now)
            {
                reason = "jwt-expired";
                return null;
            }

            if (root.TryGetProperty("nbf", out var nbf) && nbf.GetInt64() - policy.ClockSkewSeconds > now)
            {
                reason = "jwt-not-yet-valid";
                return null;
            }

            reason = "jwt-hmac-valid";
            return sub.GetString();
        }
        catch
        {
            reason = "jwt-json-invalid";
            return null;
        }
    }

    private static byte[] Base64UrlDecode(string input)
    {
        var value = input.Replace('-', '+').Replace('_', '/');
        value = value.PadRight(value.Length + (4 - value.Length % 4) % 4, '=');
        return Convert.FromBase64String(value);
    }

    private async Task RejectAsync(string reason, Dictionary<string, object?> observed)
    {
        observed["associationDecision"] = "reject";
        observed["associationRejectReason"] = reason;
        Sp0dLog.Write("server-qr", "association_rejected", observed);
        await SendAssociationRejectAsync(DicomRejectResult.Permanent, DicomRejectSource.ServiceUser, DicomRejectReason.NoReasonGiven);
    }

    public Task<DicomCEchoResponse> OnCEchoRequestAsync(DicomCEchoRequest request)
    {
        Sp0dLog.Write("server-qr", "c_echo_request", new
        {
            messageId = request.MessageID,
            callingAe = Association?.CallingAE,
            calledAe = Association?.CalledAE,
        });
        return Task.FromResult(new DicomCEchoResponse(request, DicomStatus.Success));
    }

    public async IAsyncEnumerable<DicomCFindResponse> OnCFindRequestAsync(DicomCFindRequest request)
    {
        var dataset = request.Dataset;
        var patientIdQuery = GetString(dataset, DicomTag.PatientID);
        var studyUidQuery = GetString(dataset, DicomTag.StudyInstanceUID);
        var accessionQuery = GetString(dataset, DicomTag.AccessionNumber);
        Sp0dLog.Write("server-qr", "c_find_request", new
        {
            sopClass = request.SOPClassUID.UID,
            level = request.Level.ToString(),
            queryPatientId = patientIdQuery,
            queryStudyInstanceUid = studyUidQuery,
            queryAccessionNumber = accessionQuery,
        });

        var matches = QrRuntime.Studies.Where(study =>
            Matches(study.PatientId, patientIdQuery) &&
            Matches(study.StudyInstanceUid, studyUidQuery) &&
            Matches(study.AccessionNumber, accessionQuery)).ToList();

        foreach (var study in matches)
        {
            yield return new DicomCFindResponse(request, DicomStatus.Pending)
            {
                Dataset = study.CreateStudyResult(),
                Remaining = Math.Max(0, matches.Count - 1),
                Completed = 1,
            };
        }

        Sp0dLog.Write("server-qr", "c_find_completed", new { matched = matches.Count, studyUids = matches.Select(s => s.StudyInstanceUid).ToArray() });
        yield return new DicomCFindResponse(request, DicomStatus.Success)
        {
            Remaining = 0,
            Completed = matches.Count,
        };
        await Task.CompletedTask;
    }

    public async IAsyncEnumerable<DicomCGetResponse> OnCGetRequestAsync(DicomCGetRequest request)
    {
        var dataset = request.Dataset;
        var studyUid = GetString(dataset, DicomTag.StudyInstanceUID);
        var matchingStudies = QrRuntime.Studies.Where(study => string.IsNullOrEmpty(studyUid) || study.StudyInstanceUid == studyUid).ToList();
        var instances = matchingStudies.SelectMany(study => study.Instances).ToList();
        Sp0dLog.Write("server-qr", "c_get_request", new
        {
            sopClass = request.SOPClassUID.UID,
            level = request.Level.ToString(),
            studyInstanceUid = studyUid,
            matchedStudies = matchingStudies.Count,
            matchedInstances = instances.Count,
            storagePresentationContexts = Association?.PresentationContexts
                .Where(pc => pc.Result == DicomPresentationContextResult.Accept &&
                             (pc.AbstractSyntax == DicomUID.CTImageStorage || pc.AbstractSyntax == DicomUID.MRImageStorage))
                .Select(pc => new { id = pc.ID, uid = pc.AbstractSyntax.UID, userRole = pc.UserRole, providerRole = pc.ProviderRole }).ToArray(),
        });

        if (string.IsNullOrEmpty(studyUid) || instances.Count == 0)
        {
            yield return new DicomCGetResponse(request, DicomStatus.Success)
            {
                Remaining = 0,
                Completed = 0,
                Failures = 0,
                Warnings = 0,
            };
            yield break;
        }

        yield return new DicomCGetResponse(request, DicomStatus.Pending)
        {
            Remaining = instances.Count,
            Completed = 0,
            Failures = 0,
            Warnings = 0,
        };

        var sent = 0;
        foreach (var instance in instances)
        {
            var storeRequest = new DicomCStoreRequest(instance.File, DicomPriority.Medium);
            storeRequest.OnResponseReceived = (_, response) =>
            {
                Interlocked.Increment(ref _cStoreResponses);
                if (response.Status == DicomStatus.Success)
                {
                    Interlocked.Increment(ref _cStoreSuccesses);
                }
                Sp0dLog.Write("server-qr", "c_store_subop_response", new
                {
                    sopInstanceUid = instance.SopInstanceUid,
                    status = response.Status.ToString(),
                    statusCode = $"0x{response.Status.Code:X4}",
                });
            };
            await SendRequestAsync(storeRequest);
            sent++;
            Sp0dLog.Write("server-qr", "c_store_subop_queued", new
            {
                sopInstanceUid = instance.SopInstanceUid,
                messageId = storeRequest.MessageID,
                transferSyntax = instance.File.Dataset.InternalTransferSyntax.UID.UID,
            });
            yield return new DicomCGetResponse(request, DicomStatus.Pending)
            {
                Remaining = Math.Max(0, instances.Count - sent),
                Completed = sent,
                Failures = 0,
                Warnings = 0,
            };
        }

        Sp0dLog.Write("server-qr", "c_get_completed", new
        {
            matchedInstances = instances.Count,
            queued = sent,
            cStoreResponsesObserved = _cStoreResponses,
            cStoreSuccessesObserved = _cStoreSuccesses,
        });
        yield return new DicomCGetResponse(request, DicomStatus.Success)
        {
            Remaining = 0,
            Completed = sent,
            Failures = 0,
            Warnings = 0,
        };
    }

    private static string GetString(DicomDataset? dataset, DicomTag tag)
        => dataset is not null && dataset.TryGetSingleValue(tag, out string value) ? value ?? "" : "";

    private static bool Matches(string value, string query)
    {
        if (string.IsNullOrEmpty(query) || query == "*")
        {
            return true;
        }

        var pattern = "^" + Regex.Escape(query).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(value, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason)
        => Sp0dLog.Write("server-qr", "association_aborted", new { source = source.ToString(), reason = reason.ToString() });

    public void OnConnectionClosed(Exception exception)
        => Sp0dLog.Write("server-qr", "connection_closed", new { error = exception?.GetType().Name ?? "none" });
}
