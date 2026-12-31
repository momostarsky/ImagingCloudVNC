using System.Collections.Concurrent;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client;
using FellowOakDicom.Network.Tls;

namespace CloudVNA.Spike.Sp0D;

internal sealed class ClientOptions
{
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 11112;
    public string FixturesDir { get; init; } = "";
    public string Scenario { get; init; } = "";
    public string CallingAe { get; init; } = "SP0D_SCU_01";
    public string CalledAe { get; init; } = "CVNA_QR_SCP";
}

internal sealed record ClientScenarioResult(bool Passed, string Observed, string Detail);

internal static class ClientRunner
{
    private const string RegisteredCallingAe = "SP0D_SCU_01";

    public static async Task<int> RunAsync(ClientOptions options)
    {
        Sp0dLog.Write("client", "scenario_start", new { scenario = options.Scenario, host = options.Host, port = options.Port });
        ClientScenarioResult result;
        try
        {
            result = options.Scenario switch
            {
                "echo-baseline" => await RunEchoAsync(options, "registered", RegisteredCallingAe, null, expectSuccess: true),
                "echo-wrong-ae" => await RunEchoAsync(options, "registered", "SP0D_SCU_WRONG", null, expectSuccess: false, expectedReject: true),
                "echo-unregistered-cert" => await RunEchoAsync(options, "unregistered", RegisteredCallingAe, null, expectSuccess: false, expectedReject: true),
                "echo-untrusted-cert" => await RunEchoAsync(options, "rogue", RegisteredCallingAe, null, expectSuccess: false, expectedReject: false),
                "echo-no-client-cert" => await RunEchoAsync(options, "none", RegisteredCallingAe, null, expectSuccess: false, expectedReject: false),
                "plain-probe" => await RunPlainProbeAsync(options),
                "ui-username" => await RunUserIdentityAsync(options, "Username", expectAccepted: false),
                "ui-username-passcode-valid" => await RunUserIdentityAsync(options, "UsernameAndPasscodeValid", expectAccepted: true),
                "ui-username-passcode-invalid" => await RunUserIdentityAsync(options, "UsernameAndPasscodeInvalid", expectAccepted: false),
                "ui-kerberos" => await RunUserIdentityAsync(options, "Kerberos", expectAccepted: false),
                "ui-saml" => await RunUserIdentityAsync(options, "Saml", expectAccepted: false),
                "ui-jwt-valid" => await RunUserIdentityAsync(options, "JwtValid", expectAccepted: true),
                "ui-jwt-invalid" => await RunUserIdentityAsync(options, "JwtInvalid", expectAccepted: false),
                "ui-required-absent" => await RunEchoAsync(options, "registered", RegisteredCallingAe, null, expectSuccess: false, expectedReject: true),
                "find-study" => await RunFindAsync(options),
                "get-study" => await RunGetAsync(options),
                _ => new ClientScenarioResult(false, "unknown-scenario", $"scenario={options.Scenario}"),
            };
        }
        catch (Exception ex)
        {
            result = new ClientScenarioResult(false, "unhandled-exception", $"type={ex.GetType().Name} message={Sanitize(ex.Message)}");
        }

        Sp0dLog.Write("client", "scenario_result", new
        {
            scenario = options.Scenario,
            passed = result.Passed,
            observed = result.Observed,
            detail = result.Detail,
        });
        Console.WriteLine($"SP0D_CLIENT_CASE scenario={options.Scenario} expected={(options.Scenario.Contains("baseline") || options.Scenario == "find-study" || options.Scenario == "get-study" || options.Scenario == "ui-username-passcode-valid" || options.Scenario == "ui-jwt-valid" ? "accept" : "reject")} observed={result.Observed} result={(result.Passed ? "PASS" : "FAIL")} detail={result.Detail}");
        return result.Passed ? 0 : 1;
    }

    private static string Sanitize(string text)
        => text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");

    private static string FixturePath(ClientOptions options, string name) => Path.Combine(options.FixturesDir, name);

    private static X509Certificate2 LoadPemCertificate(string certPath, string keyPath)
    {
        var pem = X509Certificate2.CreateFromPemFile(certPath, keyPath);
        return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);
    }

    private static DefaultTlsInitiator CreateTlsInitiator(ClientOptions options, string clientKind)
    {
        var ca = X509CertificateLoader.LoadCertificateFromFile(FixturePath(options, "ca.crt"));
        var initiator = new DefaultTlsInitiator
        {
            Protocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CheckCertificateRevocation = false,
        };

        switch (clientKind)
        {
            case "registered":
                initiator.Certificates = new X509CertificateCollection { LoadPemCertificate(FixturePath(options, "registered-client.crt"), FixturePath(options, "registered-client.key")) };
                break;
            case "unregistered":
                initiator.Certificates = new X509CertificateCollection { LoadPemCertificate(FixturePath(options, "unregistered-client.crt"), FixturePath(options, "unregistered-client.key")) };
                break;
            case "rogue":
                initiator.Certificates = new X509CertificateCollection { LoadPemCertificate(FixturePath(options, "rogue-client.crt"), FixturePath(options, "rogue-client.key")) };
                break;
            case "none":
                initiator.Certificates = new X509CertificateCollection();
                break;
        }

        initiator.CertificateValidationCallback = (_, certificate, _, errors) =>
        {
            if (certificate is null)
            {
                Sp0dLog.Write("client-tls", "server_certificate", new { accepted = false, reason = "missing-server-certificate" });
                return false;
            }

            var cert = certificate as X509Certificate2 ?? new X509Certificate2(certificate);
            var chainOk = Sp0dTlsAcceptor.ValidateChain(cert, ca);
            var nameMismatch = (errors & SslPolicyErrors.RemoteCertificateNameMismatch) != 0;
            var accepted = chainOk && !nameMismatch;
            Sp0dLog.Write("client-tls", "server_certificate", new
            {
                accepted,
                chainTrusted = chainOk,
                nameMismatch,
                serverCertFingerprintSha256 = Sp0dTlsAcceptor.CertFingerprint(cert),
                subject = cert.Subject,
            });
            return accepted;
        };
        return initiator;
    }

    private static IDicomClient CreateClient(ClientOptions options, DefaultTlsInitiator initiator, string callingAe)
        => DicomClientFactory.Create(options.Host, options.Port, initiator, callingAe, options.CalledAe);

    private static void AttachAssociationEvents(IDicomClient client, Action<bool> setAccepted, Action<string> setRejectDetail)
    {
        client.AssociationAccepted += (_, _) => setAccepted(true);
        client.AssociationRejected += (_, e) =>
        {
            setAccepted(false);
            setRejectDetail($"result={e.Result} source={e.Source} reason={e.Reason}");
        };
    }

    private static async Task<ClientScenarioResult> RunEchoAsync(
        ClientOptions options, string clientKind, string callingAe,
        DicomUserIdentityNegotiation? userIdentity, bool expectSuccess, bool expectedReject = false,
        string? expectNoRejectDetail = null)
    {
        var initiator = CreateTlsInitiator(options, clientKind);
        var client = CreateClient(options, initiator, callingAe);
        client.NegotiateAsyncOps(1, 1);
        var accepted = false;
        var rejected = false;
        var rejectDetail = "";
        AttachAssociationEvents(client, v => accepted = v, d => { rejected = true; rejectDetail = d; });
        if (userIdentity is not null)
        {
            client.NegotiateUserIdentity(userIdentity);
            client.RequireSuccessfulUserIdentityNegotiation = true;
        }

        var request = new DicomCEchoRequest();
        DicomCEchoResponse? response = null;
        request.OnResponseReceived = (_, rsp) => response = rsp;
        await client.AddRequestAsync(request);
        string? errorType = null;
        string? errorMessage = null;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            await client.SendAsync(cts.Token);
        }
        catch (Exception ex)
        {
            errorType = ex.GetType().Name;
            errorMessage = Sanitize(ex.Message);
        }

        var echoStatus = response?.Status.ToString() ?? "none";
        var observed = response?.Status == DicomStatus.Success ? "echo-success"
            : rejected ? "association-rejected"
            : errorType is not null ? $"client-error:{errorType}"
            : "no-response";
        var passed = expectSuccess
            ? accepted && response?.Status == DicomStatus.Success && errorType is null
            : !expectSuccess && (errorType is not null || rejected) && (response?.Status != DicomStatus.Success);
        if (expectedReject && expectNoRejectDetail is null && !rejected && errorType is null)
        {
            passed = false;
        }

        Sp0dLog.Write("client", "echo_case", new
        {
            clientKind,
            callingAe,
            accepted,
            rejected,
            rejectDetail,
            echoStatus,
            errorType,
            errorMessage,
            observed,
        });
        return new ClientScenarioResult(passed, observed, $"accepted={accepted} rejected={rejected} echoStatus={echoStatus} errorType={errorType ?? "none"} rejectDetail={rejectDetail}");
    }

    private static async Task<ClientScenarioResult> RunPlainProbeAsync(ClientOptions options)
    {
        // 明文客户端连接要求 TLS 的端口：服务端 TLS 握手失败，客户端无法完成 C-ECHO。
        var client = DicomClientFactory.Create(options.Host, options.Port, false, RegisteredCallingAe, options.CalledAe);
        var request = new DicomCEchoRequest();
        await client.AddRequestAsync(request);
        string? errorType = null;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        try
        {
            await client.SendAsync(cts.Token);
        }
        catch (Exception ex)
        {
            errorType = ex.GetType().Name;
        }

        var passed = errorType is not null;
        var observed = errorType is null ? "unexpected-plaintext-success" : $"plaintext-rejected:{errorType}";
        Sp0dLog.Write("client", "plain_probe", new { passed, errorType, observed });
        return new ClientScenarioResult(passed, observed, $"errorType={errorType ?? "none"}");
    }

    private static async Task<ClientScenarioResult> RunUserIdentityAsync(ClientOptions options, string variant, bool expectAccepted)
    {
        var policy = JsonSerializer.Deserialize<IdentityPolicy>(
            File.ReadAllText(FixturePath(options, "user-identity-policy.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var ui = variant switch
        {
            "Username" => new DicomUserIdentityNegotiation { UserIdentityType = DicomUserIdentityType.Username, PrimaryField = "sp0d-doctor", PositiveResponseRequested = true },
            "UsernameAndPasscodeValid" => new DicomUserIdentityNegotiation { UserIdentityType = DicomUserIdentityType.UsernameAndPasscode, PrimaryField = policy.Users[0].Username, SecondaryField = policy.Users[0].Passcode, PositiveResponseRequested = true },
            "UsernameAndPasscodeInvalid" => new DicomUserIdentityNegotiation { UserIdentityType = DicomUserIdentityType.UsernameAndPasscode, PrimaryField = policy.Users[0].Username, SecondaryField = "sp0d-wrong-passcode", PositiveResponseRequested = true },
            "Kerberos" => new DicomUserIdentityNegotiation { UserIdentityType = DicomUserIdentityType.Kerberos, PrimaryField = "sp0d-krb-principal@SP0D.TEST", PositiveResponseRequested = true },
            "Saml" => new DicomUserIdentityNegotiation { UserIdentityType = DicomUserIdentityType.Saml, PrimaryField = "<saml:Assertion>sp0d</saml:Assertion>", PositiveResponseRequested = true },
            "JwtValid" => new DicomUserIdentityNegotiation { UserIdentityType = DicomUserIdentityType.Jwt, PrimaryField = BuildJwt(policy.Jwt, tamper: false), PositiveResponseRequested = true },
            "JwtInvalid" => new DicomUserIdentityNegotiation { UserIdentityType = DicomUserIdentityType.Jwt, PrimaryField = BuildJwt(policy.Jwt, tamper: true), PositiveResponseRequested = true },
            _ => throw new ArgumentException($"unknown user identity variant: {variant}"),
        };
        var subResult = await RunEchoAsync(options, "registered", RegisteredCallingAe, ui, expectSuccess: expectAccepted, expectedReject: !expectAccepted);
        Sp0dLog.Write("client", "user_identity_variant", new
        {
            variant,
            identityType = ui.UserIdentityType?.ToString(),
            expectAccepted,
            accepted = subResult.Passed && expectAccepted,
            passed = subResult.Passed,
        });
        return subResult;
    }

    private static string BuildJwt(JwtPolicy policy, bool tamper)
    {
        var key = Convert.FromHexString(policy.HmacKeyHex);
        if (tamper)
        {
            key[0] ^= 0xFF;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["alg"] = "HS256", ["typ"] = "JWT" }));
        var payload = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["iss"] = policy.Issuer,
            ["aud"] = policy.Audience,
            ["sub"] = policy.Subject,
            ["iat"] = now,
            ["nbf"] = now - 5,
            ["exp"] = now + 300,
            ["jti"] = "sp0d-test-jwt",
        }));
        var signingInput = Encoding.ASCII.GetBytes(header + "." + payload);
        var signature = Base64UrlEncode(HMACSHA256.HashData(key, signingInput));
        return header + "." + payload + "." + signature;
    }

    private static string Base64UrlEncode(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static async Task<ClientScenarioResult> RunFindAsync(ClientOptions options)
    {
        var initiator = CreateTlsInitiator(options, "registered");
        var client = CreateClient(options, initiator, RegisteredCallingAe);
        var accepted = false;
        var rejectDetail = "";
        AttachAssociationEvents(client, v => accepted = v, d => rejectDetail = d);
        var request = DicomCFindRequest.CreateStudyQuery(patientId: "SP0D-P001");
        var matches = new List<DicomDataset>();
        var statuses = new List<string>();
        request.OnResponseReceived = (_, response) =>
        {
            statuses.Add(response.Status.ToString());
            if (response.Status == DicomStatus.Pending && response.Dataset is not null)
            {
                matches.Add(response.Dataset);
            }
        };
        await client.AddRequestAsync(request);
        string? errorType = null;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try
        {
            await client.SendAsync(cts.Token);
        }
        catch (Exception ex)
        {
            errorType = ex.GetType().Name;
        }

        var finalSuccess = statuses.Count > 0 && statuses[^1] == DicomStatus.Success.ToString();
        var studyUids = matches.Select(ds => ds.GetSingleValueOrDefault(DicomTag.StudyInstanceUID, "")).Where(x => x.Length > 0).ToArray();
        var passed = accepted && errorType is null && finalSuccess && matches.Any(ds =>
            ds.GetSingleValueOrDefault(DicomTag.StudyInstanceUID, "") == QrFixtures.CtStudyUid &&
            ds.GetSingleValueOrDefault(DicomTag.PatientID, "") == "SP0D-P001");
        var observed = passed ? "c-find-success" : "c-find-failed";
        Sp0dLog.Write("client", "find_case", new
        {
            accepted,
            rejectDetail,
            errorType,
            statuses,
            matches = matches.Count,
            studyUids,
            passed,
            observed,
        });
        return new ClientScenarioResult(passed, observed, $"accepted={accepted} matches={matches.Count} statuses={string.Join(",", statuses)} studyUids={string.Join(",", studyUids)}");
    }

    private static async Task<ClientScenarioResult> RunGetAsync(ClientOptions options)
    {
        var initiator = CreateTlsInitiator(options, "registered");
        var client = CreateClient(options, initiator, RegisteredCallingAe);
        var accepted = false;
        var rejectDetail = "";
        AttachAssociationEvents(client, v => accepted = v, d => rejectDetail = d);

        var storagePc = new DicomPresentationContext(1, DicomUID.CTImageStorage, false, true);
        storagePc.AddTransferSyntax(DicomTransferSyntax.ExplicitVRLittleEndian);
        storagePc.AddTransferSyntax(DicomTransferSyntax.ImplicitVRLittleEndian);
        client.AdditionalPresentationContexts.Add(storagePc);

        var storedInstances = new ConcurrentBag<string>();
        client.OnCStoreRequest = req =>
        {
            var sopUid = req.File?.Dataset.GetSingleValueOrDefault(DicomTag.SOPInstanceUID, "") ?? "";
            storedInstances.Add(sopUid);
            Sp0dLog.Write("client", "c_store_received", new { sopInstanceUid = sopUid, transferSyntax = req.File?.Dataset.InternalTransferSyntax.UID.UID });
            return Task.FromResult(new DicomCStoreResponse(req, DicomStatus.Success));
        };

        var request = new DicomCGetRequest(QrFixtures.CtStudyUid, DicomPriority.Medium);
        var statuses = new List<string>();
        DicomCGetResponse? finalResponse = null;
        request.OnResponseReceived = (_, response) =>
        {
            statuses.Add(response.Status.ToString());
            finalResponse = response;
        };
        await client.AddRequestAsync(request);
        string? errorType = null;
        string? errorMessage = null;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            await client.SendAsync(cts.Token);
        }
        catch (Exception ex)
        {
            errorType = ex.GetType().Name;
            errorMessage = Sanitize(ex.Message);
        }

        var completed = finalResponse?.Completed ?? 0;
        var passed = accepted && errorType is null && storedInstances.Count >= 2 &&
                     statuses.Count > 0 && statuses[^1] == DicomStatus.Success.ToString();
        var observed = passed ? "c-get-success" : "c-get-failed";
        Sp0dLog.Write("client", "get_case", new
        {
            accepted,
            rejectDetail,
            errorType,
            errorMessage,
            statuses,
            storedCount = storedInstances.Count,
            storedInstances = storedInstances.OrderBy(x => x).ToArray(),
            completed,
            passed,
            observed,
        });
        return new ClientScenarioResult(passed, observed, $"accepted={accepted} stored={storedInstances.Count} completed={completed} statuses={string.Join(",", statuses)} errorType={errorType ?? "none"}");
    }
}
