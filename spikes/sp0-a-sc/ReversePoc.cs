using System.Net.Security;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Client.Advanced.Association;
using FellowOakDicom.Network.Client.Advanced.Connection;
using FellowOakDicom.Network.Tls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

internal static class ReverseLog
{
    private static readonly object Sync = new();

    public static void Write(string channel, string message)
    {
        lock (Sync)
        {
            Console.WriteLine($"[{channel}] {message}");
            Console.Out.Flush();
        }
    }
}

internal sealed record TlsFixtures(
    string Directory,
    string CaCertPath,
    string ServerCertPath,
    string ServerKeyPath,
    string ClientCertPath,
    string ClientKeyPath,
    string CaSha256,
    string ServerSha256,
    string ClientSha256)
{
    public static TlsFixtures Load(string directory)
    {
        var manifestPath = Path.Combine(directory, "fixture-manifest.json");
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var certificates = document.RootElement.GetProperty("certificates");

        string Sha256(string name) =>
            certificates.GetProperty(name).GetProperty("sha256").GetString()
            ?? throw new InvalidOperationException($"missing certificates.{name}.sha256");

        return new TlsFixtures(
            directory,
            Path.Combine(directory, "ca.crt"),
            Path.Combine(directory, "server.crt"),
            Path.Combine(directory, "server.key"),
            Path.Combine(directory, "client.crt"),
            Path.Combine(directory, "client.key"),
            Sha256("ca"),
            Sha256("server"),
            Sha256("client"));
    }
}

internal static class TlsCertificateLoader
{
    public static X509Certificate2 LoadWithKey(string certPath, string keyPath)
    {
        var pem = X509Certificate2.CreateFromPemFile(certPath, keyPath);
        var pkcs12 = pem.Export(X509ContentType.Pkcs12);
        return X509CertificateLoader.LoadPkcs12(pkcs12, password: null);
    }

    public static X509Certificate2 Load(string certPath) =>
        X509CertificateLoader.LoadCertificate(File.ReadAllBytes(certPath));
}

internal sealed class PeerValidationState
{
    private const string ClientAuthOid = "1.3.6.1.5.5.7.3.2";
    private const string ServerAuthOid = "1.3.6.1.5.5.7.3.1";

    public string Fingerprint { get; private set; } = "none";
    public bool FingerprintMatch { get; private set; }
    public bool ChainValid { get; private set; }
    public bool NameValid { get; private set; } = true;
    public bool Accepted { get; private set; }
    public string FailureReason { get; private set; } = "none";

    public bool EvaluateAsServerPeer(X509Certificate2 caCertificate, string expectedFingerprint, X509Certificate? certificate, SslPolicyErrors errors) =>
        Evaluate(caCertificate, expectedFingerprint, ClientAuthOid, certificate, errors);

    public bool EvaluateAsClientPeer(X509Certificate2 caCertificate, string expectedFingerprint, X509Certificate? certificate, SslPolicyErrors errors) =>
        Evaluate(caCertificate, expectedFingerprint, ServerAuthOid, certificate, errors);

    private bool Evaluate(
        X509Certificate2 caCertificate,
        string expectedFingerprint,
        string expectedEkuOid,
        X509Certificate? certificate,
        SslPolicyErrors errors)
    {
        if (certificate is null)
        {
            FailureReason = "no-peer-certificate";
            Accepted = false;
            return false;
        }

        var raw = certificate.GetRawCertData();
        Fingerprint = Convert.ToHexString(SHA256.HashData(raw)).ToLowerInvariant();
        using var parsed = X509CertificateLoader.LoadCertificate(raw);
        ChainValid = BuildChain(parsed, caCertificate, expectedEkuOid);
        NameValid = (errors & SslPolicyErrors.RemoteCertificateNameMismatch) == 0;
        FingerprintMatch = string.Equals(Fingerprint, expectedFingerprint, StringComparison.OrdinalIgnoreCase);
        Accepted = ChainValid && NameValid && FingerprintMatch;
        if (!Accepted)
        {
            FailureReason = !FingerprintMatch
                ? "fingerprint-mismatch"
                : !ChainValid
                    ? "chain-invalid"
                    : "name-mismatch";
        }

        return Accepted;
    }

    private static bool BuildChain(X509Certificate2 certificate, X509Certificate2 caCertificate, string ekuOid)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(caCertificate);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid(ekuOid));
        return chain.Build(certificate);
    }
}

internal sealed class RecordingStream : Stream
{
    private readonly Stream _inner;
    private readonly FileStream _inbound;
    private readonly FileStream _outbound;

    public RecordingStream(Stream inner, string inboundPath, string outboundPath)
    {
        _inner = inner;
        _inbound = new FileStream(inboundPath, FileMode.Create, FileAccess.Write, FileShare.Read);
        _outbound = new FileStream(outboundPath, FileMode.Create, FileAccess.Write, FileShare.Read);
    }

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => _inner.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush() => _inner.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => _inner.FlushAsync(cancellationToken);

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        if (read > 0)
        {
            Record(_inbound, buffer.AsSpan(offset, read));
        }

        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken);
        if (read > 0)
        {
            Record(_inbound, buffer.Span[..read]);
        }

        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var read = await _inner.ReadAsync(buffer, offset, count, cancellationToken);
        if (read > 0)
        {
            Record(_inbound, buffer.AsSpan(offset, read));
        }

        return read;
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Record(_outbound, buffer.AsSpan(offset, count));
        _inner.Write(buffer, offset, count);
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Record(_outbound, buffer.Span);
        await _inner.WriteAsync(buffer, cancellationToken);
    }

    public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        Record(_outbound, buffer.AsSpan(offset, count));
        await _inner.WriteAsync(buffer, offset, count, cancellationToken);
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
            _inbound.Dispose();
            _outbound.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void Record(FileStream file, ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        lock (file)
        {
            file.Write(data);
            file.Flush();
        }
    }
}

internal sealed class RecordingTlsAcceptor : ITlsAcceptor
{
    private readonly TlsFixtures _fixtures;
    private readonly string _captureDir;
    private readonly string _expectedClientSha256;
    private readonly X509Certificate2 _caCertificate;
    private readonly X509Certificate2 _serverCertificate;

    public RecordingTlsAcceptor(TlsFixtures fixtures, string captureDir, string expectedClientSha256)
    {
        _fixtures = fixtures;
        _captureDir = captureDir;
        _expectedClientSha256 = expectedClientSha256;
        _caCertificate = TlsCertificateLoader.Load(fixtures.CaCertPath);
        _serverCertificate = TlsCertificateLoader.LoadWithKey(fixtures.ServerCertPath, fixtures.ServerKeyPath);
    }

    public Stream AcceptTls(Stream stream, string remoteIp, int port)
    {
        Directory.CreateDirectory(_captureDir);
        var state = new PeerValidationState();
        SslStream? ssl = null;
        try
        {
            ssl = new SslStream(
                stream,
                leaveInnerStreamOpen: false,
                (_, certificate, _, errors) =>
                    state.EvaluateAsServerPeer(_caCertificate, _expectedClientSha256, certificate, errors));
            ssl.AuthenticateAsServer(
                _serverCertificate,
                clientCertificateRequired: true,
                enabledSslProtocols: SslProtocols.Tls12 | SslProtocols.Tls13,
                checkCertificateRevocation: false);
            ReverseLog.Write(
                "TLS",
                $"TLS_ACCEPT remoteIp={remoteIp} port={port} tls={ssl.SslProtocol} cipher={ssl.NegotiatedCipherSuite} " +
                $"clientFingerprint={state.Fingerprint} expectedClientSha256={_expectedClientSha256} " +
                $"fingerprintMatch={Bool(state.FingerprintMatch)} chainValid={Bool(state.ChainValid)} " +
                $"nameValid={Bool(state.NameValid)} result=PASS");
            return new RecordingStream(
                ssl,
                Path.Combine(_captureDir, "c2s.bin"),
                Path.Combine(_captureDir, "s2c.bin"));
        }
        catch (Exception ex)
        {
            ReverseLog.Write(
                "TLS",
                $"TLS_ACCEPT_FAILED remoteIp={remoteIp} port={port} clientFingerprint={state.Fingerprint} " +
                $"expectedClientSha256={_expectedClientSha256} fingerprintMatch={Bool(state.FingerprintMatch)} " +
                $"chainValid={Bool(state.ChainValid)} nameValid={Bool(state.NameValid)} " +
                $"error={ex.GetType().Name}:{ex.Message} result=FAIL");
            ssl?.Dispose();
            throw;
        }
    }

    private static string Bool(bool value) => value ? "True" : "False";
}

internal sealed class DiagnosticTlsInitiator : ITlsInitiator
{
    private readonly string _expectedServerSha256;
    private readonly X509Certificate2 _caCertificate;
    private readonly X509Certificate2 _clientCertificate;

    public DiagnosticTlsInitiator(TlsFixtures fixtures, string expectedServerSha256)
    {
        _expectedServerSha256 = expectedServerSha256;
        _caCertificate = TlsCertificateLoader.Load(fixtures.CaCertPath);
        _clientCertificate = TlsCertificateLoader.LoadWithKey(fixtures.ClientCertPath, fixtures.ClientKeyPath);
    }

    public bool Attempted { get; private set; }
    public bool Succeeded { get; private set; }
    public bool FingerprintMatch { get; private set; }
    public bool ChainValid { get; private set; }
    public bool NameValid { get; private set; }
    public string PeerFingerprint { get; private set; } = "none";
    public string FailureReason { get; private set; } = "none";

    public Stream InitiateTls(Stream stream, string remoteIp, int remotePort)
    {
        Attempted = true;
        var state = new PeerValidationState();
        SslStream? ssl = null;
        try
        {
            ssl = new SslStream(
                stream,
                leaveInnerStreamOpen: false,
                (_, certificate, _, errors) =>
                    state.EvaluateAsClientPeer(_caCertificate, _expectedServerSha256, certificate, errors));
            ssl.AuthenticateAsClient(
                remoteIp,
                new X509CertificateCollection { _clientCertificate },
                SslProtocols.Tls12 | SslProtocols.Tls13,
                checkCertificateRevocation: false);
            Succeeded = true;
            FingerprintMatch = state.FingerprintMatch;
            ChainValid = state.ChainValid;
            NameValid = state.NameValid;
            PeerFingerprint = state.Fingerprint;
            ReverseLog.Write(
                "TLS",
                $"TLS_INITIATE remoteIp={remoteIp} port={remotePort} tls={ssl.SslProtocol} cipher={ssl.NegotiatedCipherSuite} " +
                $"serverFingerprint={state.Fingerprint} expectedServerSha256={_expectedServerSha256} " +
                $"fingerprintMatch={Bool(state.FingerprintMatch)} chainValid={Bool(state.ChainValid)} " +
                $"nameValid={Bool(state.NameValid)} result=PASS");
            return ssl;
        }
        catch (Exception ex)
        {
            FingerprintMatch = state.FingerprintMatch;
            ChainValid = state.ChainValid;
            NameValid = state.NameValid;
            PeerFingerprint = state.Fingerprint;
            FailureReason = state.FailureReason;
            ReverseLog.Write(
                "TLS",
                $"TLS_INITIATE_FAILED remoteIp={remoteIp} port={remotePort} serverFingerprint={state.Fingerprint} " +
                $"expectedServerSha256={_expectedServerSha256} fingerprintMatch={Bool(state.FingerprintMatch)} " +
                $"chainValid={Bool(state.ChainValid)} nameValid={Bool(state.NameValid)} " +
                $"failureReason={state.FailureReason} error={ex.GetType().Name}:{ex.Message} result=FAIL");
            ssl?.Dispose();
            throw;
        }
    }

    private static string Bool(bool value) => value ? "True" : "False";
}

internal static class GatewayRuntime
{
    public static string AcRoleMode { get; set; } = "ok";
}

internal static class ReversePoc
{
    public static IServiceProvider? ServiceProvider { get; set; }

    public const string CallingAe = "CVNA_SC_SCP";
    public const string CalledAe = "GW_CALLBACK";
    public const string TransactionUid = "1.2.826.0.1.3680043.10.9999.1.1";
    public const string ReferencedSopClass = "1.2.840.10008.5.1.4.1.1.2";

    public static readonly string[] SuccessInstances =
    {
        "1.2.826.0.1.3680043.10.9999.2.1",
        "1.2.826.0.1.3680043.10.9999.2.2",
    };

    public static async Task<int> RunGatewayAsync(string[] args)
    {
        var port = ParseInt(args, "--port");
        var acRole = ParseString(args, "--ac-role");
        var fixturesDir = ParseString(args, "--fixtures-dir");
        var captureDir = ParseString(args, "--capture-dir");
        if (acRole is not ("ok" or "00" or "10"))
        {
            throw new ArgumentException($"unknown --ac-role: {acRole}");
        }

        var fixtures = TlsFixtures.Load(fixturesDir);
        GatewayRuntime.AcRoleMode = acRole;
        var acceptor = new RecordingTlsAcceptor(fixtures, captureDir, fixtures.ClientSha256);
        using var server = DicomServerFactory.Create<Sp0AGatewayScp>(
            "127.0.0.1",
            port,
            acceptor,
            Encoding.UTF8,
            NullLogger.Instance,
            null!,
            _ => { });
        ReverseLog.Write(
            "GW",
            $"GW_LISTEN host=127.0.0.1 port={port} callingAE={CallingAe} calledAE={CalledAe} " +
            $"rqRole=(0,1) acRoleMode={acRole} captureDir={captureDir}");

        await Task.Delay(Timeout.InfiniteTimeSpan);
        return 0;
    }

    public static async Task<int> RunClientAsync(string[] args)
    {
        var port = ParseInt(args, "--port");
        var caseName = ParseString(args, "--case");
        var fixturesDir = ParseString(args, "--fixtures-dir");
        var scenario = ReverseClientCase.ByName(caseName);
        var fixtures = TlsFixtures.Load(fixturesDir);
        var expectedServerSha256 = scenario.FingerprintMismatch ? fixtures.CaSha256 : fixtures.ServerSha256;
        var initiator = new DiagnosticTlsInitiator(fixtures, expectedServerSha256);

        var services = ServiceProvider ?? throw new InvalidOperationException("service provider not initialized");
        var connectionFactory = services.GetService<IAdvancedDicomClientConnectionFactory>()
            ?? ActivatorUtilities.CreateInstance<DefaultAdvancedDicomClientConnectionFactory>(services);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        IAdvancedDicomClientConnection? connection = null;
        IAdvancedDicomClientAssociation? association = null;
        try
        {
            var connectionRequest = new AdvancedDicomClientConnectionRequest
            {
                NetworkStreamCreationOptions = new NetworkStreamCreationOptions
                {
                    Host = "127.0.0.1",
                    Port = port,
                    TlsInitiator = initiator,
                    ConnectionTimeout = TimeSpan.FromSeconds(10),
                    Timeout = TimeSpan.FromSeconds(10),
                    NoDelay = true,
                },
                FallbackEncoding = Encoding.UTF8,
                Logger = NullLogger.Instance,
                DicomServiceOptions = new DicomServiceOptions(),
                RequestHandlers = new AdvancedDicomClientConnectionRequestHandlers(),
            };
            connection = await connectionFactory.OpenConnectionAsync(connectionRequest, cts.Token);
            ReverseLog.Write("CLIENT", $"REVERSE_TCP_CONNECTED target=127.0.0.1:{port} case={caseName}");

            var associationRequest = new AdvancedDicomClientAssociationRequest
            {
                CallingAE = CallingAe,
                CalledAE = CalledAe,
                MaxAsyncOpsInvoked = 1,
                MaxAsyncOpsPerformed = 1,
            };
            var requestContext = new DicomPresentationContext(1, DicomUID.StorageCommitmentPushModel, false, true);
            requestContext.AddTransferSyntax(DicomTransferSyntax.ExplicitVRLittleEndian);
            requestContext.AddTransferSyntax(DicomTransferSyntax.ImplicitVRLittleEndian);
            associationRequest.PresentationContexts.Add(requestContext);
            ReverseLog.Write(
                "CLIENT",
                $"REVERSE_ASSOC_REQUEST callingAE={CallingAe} calledAE={CalledAe} " +
                $"abstract={DicomUID.StorageCommitmentPushModel.UID} " +
                $"rqRole=(scu={RoleText(requestContext.UserRole)},scp={RoleText(requestContext.ProviderRole)})");

            association = await connection.OpenAssociationAsync(associationRequest, cts.Token);
            var acContext = association.Association.PresentationContexts.FirstOrDefault(
                context => context.AbstractSyntax == DicomUID.StorageCommitmentPushModel);
            var roleAccepted = acContext is not null && acContext.UserRole == false && acContext.ProviderRole == true;
            ReverseLog.Write(
                "CLIENT",
                $"ROLE_SELECTION_AC expected=(scu=0,scp=1) " +
                $"actual=(scu={RoleText(acContext?.UserRole)},scp={RoleText(acContext?.ProviderRole)}) " +
                $"acceptedTransferSyntax={acContext?.AcceptedTransferSyntax?.UID.UID ?? "none"} " +
                $"result={(roleAccepted ? "PASS" : "FAIL")}");

            if (!roleAccepted)
            {
                await association.ReleaseAsync(cts.Token);
                ReverseLog.Write(
                    "CLIENT",
                    $"ROLE_GATE_BLOCKED reason=ac-role-selection-not-(0,1) neventReportSent=0 " +
                    $"release=clean result={(scenario.ExpectedRoleFailure is not null ? "PASS" : "FAIL")}");
                var gatePassed = scenario.ExpectedRoleFailure is not null;
                ReverseLog.Write(
                    "CLIENT",
                    $"CLIENT_CASE={caseName} expectation=ac-role-{scenario.ExpectedRoleFailure ?? "accepted"} " +
                    $"associationAccepted=True roleSelectionAccepted=False neventReportSent=0 " +
                    $"responseStatus=none result={(gatePassed ? "PASS" : "FAIL")}");
                return gatePassed ? 0 : 1;
            }

            if (scenario.ExpectedRoleFailure is not null)
            {
                await association.ReleaseAsync(cts.Token);
                ReverseLog.Write(
                    "CLIENT",
                    $"CLIENT_CASE={caseName} expectation=ac-role-not-(0,1) associationAccepted=True " +
                    $"roleSelectionAccepted=True unexpectedRoleAcceptance=True neventReportSent=0 result=FAIL");
                return 1;
            }

            var request = new DicomNEventReportRequest(
                DicomUID.StorageCommitmentPushModel,
                DicomUID.StorageCommitmentPushModelInstance,
                scenario.EventType)
            {
                Dataset = BuildEventDataset(scenario),
            };
            var libraryDataSetType = request.Command.GetSingleValue<ushort>(DicomTag.CommandDataSetType);
            if (libraryDataSetType != 0x0102)
            {
                // SP0-A 发现：fo-dicom 5.2.6 生成的 N-EVENT-REPORT-RQ 命令默认 Command Data Set Type=0x0202；
                // 本项目 SC 设计要求 0x0102（必有数据集），发送前显式规范化为 0x0102。
                request.Command.AddOrUpdate(DicomTag.CommandDataSetType, (ushort)0x0102);
            }

            ReverseLog.Write(
                "CLIENT",
                $"NEVENT_REQUEST_CONSTRUCTED eventTypeId={request.EventTypeID} messageId={request.MessageID} " +
                $"affectedSOPClass={request.SOPClassUID.UID} affectedSOPInstance={request.SOPInstanceUID.UID} " +
                $"libraryCommandDataSetType=0x{libraryDataSetType:X4} " +
                $"normalizedCommandDataSetType=0x{request.Command.GetSingleValue<ushort>(DicomTag.CommandDataSetType):X4} " +
                $"transactionUid={scenario.TransactionUid} successCount={scenario.SuccessInstances.Length} " +
                $"failedCount={scenario.FailedInstances.Length}");

            DicomNEventReportResponse? response = null;
            await foreach (var item in association.SendRequestAsync(request, cts.Token))
            {
                if (item is DicomNEventReportResponse eventResponse)
                {
                    response = eventResponse;
                }

                ReverseLog.Write(
                    "CLIENT",
                    $"NEVENT_RESPONSE_RECEIVED type={item.GetType().Name} status=0x{item.Status.Code:X4} " +
                    $"commandField=0x{ReadUshort(item.Command, DicomTag.CommandField):X4} " +
                    $"messageIdRespondedTo={ReadUshort(item.Command, DicomTag.MessageIDBeingRespondedTo)} " +
                    $"commandDataSetType=0x{ReadUshort(item.Command, DicomTag.CommandDataSetType):X4} " +
                    $"affectedSOPClass={ReadText(item.Command, DicomTag.AffectedSOPClassUID)} " +
                    $"affectedSOPInstance={ReadText(item.Command, DicomTag.AffectedSOPInstanceUID)} " +
                    $"eventTypeId={(item is DicomNEventReportResponse eventItem ? eventItem.EventTypeID : 0)} " +
                    $"hasDataset={item.Dataset is not null}");
            }

            await association.ReleaseAsync(cts.Token);
            ReverseLog.Write("CLIENT", $"ASSOCIATION_RELEASED case={caseName}");

            var responseCommandField = response is null ? -1 : ReadUshort(response.Command, DicomTag.CommandField);
            var responseMessageId = response is null ? -1 : ReadUshort(response.Command, DicomTag.MessageIDBeingRespondedTo);
            var responseDataSetType = response is null ? -1 : ReadUshort(response.Command, DicomTag.CommandDataSetType);
            var responseAffectedClass = response is null ? "missing" : ReadText(response.Command, DicomTag.AffectedSOPClassUID);
            var responseAffectedInstance = response is null ? "missing" : ReadText(response.Command, DicomTag.AffectedSOPInstanceUID);
            var responseCommandsValid = response is not null &&
                response.Status.Code == 0x0000 &&
                response.EventTypeID == scenario.EventType &&
                responseCommandField == 0x8100 &&
                responseMessageId == request.MessageID &&
                responseDataSetType == 0x0101 &&
                response.Dataset is null &&
                (!response.Command.Contains(DicomTag.AffectedSOPClassUID) ||
                 responseAffectedClass == DicomUID.StorageCommitmentPushModel.UID) &&
                (!response.Command.Contains(DicomTag.AffectedSOPInstanceUID) ||
                 responseAffectedInstance == DicomUID.StorageCommitmentPushModelInstance.UID);
            ReverseLog.Write(
                "CLIENT",
                $"NEVENT_RESPONSE_VALIDATED commandField=0x{responseCommandField:X4} " +
                $"messageIdRespondedTo={responseMessageId} expectedMessageId={request.MessageID} " +
                $"commandDataSetType=0x{responseDataSetType:X4} status=" +
                $"{(response is null ? "none" : $"0x{response.Status.Code:X4}")} " +
                $"affectedSOPClass={responseAffectedClass} affectedSOPInstance={responseAffectedInstance} " +
                $"result={(responseCommandsValid ? "PASS" : "FAIL")}");
            ReverseLog.Write(
                "CLIENT",
                $"NEVENT_REPORT_SENT eventTypeId={scenario.EventType} count=1 responseStatus=" +
                $"{(response is null ? "none" : $"0x{response.Status.Code:X4}")} " +
                $"result={(responseCommandsValid ? "PASS" : "FAIL")}");
            ReverseLog.Write(
                "CLIENT",
                $"CLIENT_CASE={caseName} expectation=status=0x0000 associationAccepted=True " +
                $"roleSelectionAccepted=True neventReportSent=1 responseStatus=" +
                $"{(response is null ? "none" : $"0x{response.Status.Code:X4}")} " +
                $"result={(responseCommandsValid ? "PASS" : "FAIL")}");
            return responseCommandsValid ? 0 : 1;
        }
        catch (Exception ex)
        {
            if (scenario.FingerprintMismatch && initiator.Attempted && !initiator.Succeeded && !initiator.FingerprintMatch)
            {
                ReverseLog.Write(
                    "CLIENT",
                    $"TLS_PIN_REJECTED case={caseName} peerFingerprint={initiator.PeerFingerprint} " +
                    $"expectedServerSha256={expectedServerSha256} failureReason={initiator.FailureReason} " +
                    $"error={ex.GetType().Name}:{ex.Message}");
                ReverseLog.Write(
                    "CLIENT",
                    $"NEVENT_REPORT_SENT eventTypeId={scenario.EventType} count=0 reason=tls-fingerprint-mismatch");
                ReverseLog.Write(
                    "CLIENT",
                    $"CLIENT_CASE={caseName} expectation=tls-fingerprint-mismatch " +
                    $"associationAccepted=False roleSelectionAccepted=None neventReportSent=0 " +
                    $"error={ex.GetType().Name} result=PASS");
                return 0;
            }

            ReverseLog.Write(
                "CLIENT",
                $"CLIENT_CASE={caseName} expectation=success associationAccepted={association is not null} " +
                $"neventReportSent=0 error={ex.GetType().Name}:{ex.Message} result=FAIL");
            return 1;
        }
        finally
        {
            if (association is not null)
            {
                association.Dispose();
            }

            connection?.Dispose();
        }
    }

    private static DicomDataset BuildEventDataset(ReverseClientCase scenario)
    {
        var dataset = new DicomDataset
        {
            { DicomTag.TransactionUID, scenario.TransactionUid },
        };

        if (scenario.SuccessInstances.Length > 0)
        {
            var successItems = scenario.SuccessInstances.Select(instance => new DicomDataset
            {
                { DicomTag.ReferencedSOPClassUID, ReferencedSopClass },
                { DicomTag.ReferencedSOPInstanceUID, instance },
            }).ToArray();
            dataset.Add(new DicomSequence(DicomTag.ReferencedSOPSequence, successItems));
        }

        if (scenario.FailedInstances.Length > 0)
        {
            var failedItems = scenario.FailedInstances.Select(instance => new DicomDataset
            {
                { DicomTag.ReferencedSOPClassUID, ReferencedSopClass },
                { DicomTag.ReferencedSOPInstanceUID, instance },
                { DicomTag.FailureReason, scenario.FailureReason },
            }).ToArray();
            dataset.Add(new DicomSequence(DicomTag.FailedSOPSequence, failedItems));
        }

        return dataset;
    }

    internal static string RoleText(bool? value) => value switch
    {
        true => "1",
        false => "0",
        null => "absent",
    };

    internal static ushort ReadUshort(DicomDataset command, DicomTag tag) =>
        command.TryGetSingleValue(tag, out ushort value) ? value : (ushort)0;

    internal static string ReadText(DicomDataset command, DicomTag tag) =>
        command.TryGetSingleValue(tag, out string value) && !string.IsNullOrEmpty(value) ? value : "missing";

    private static int ParseInt(string[] args, string name)
    {
        var value = ParseString(args, name);
        return int.Parse(value);
    }

    private static string ParseString(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length)
        {
            throw new ArgumentException($"missing {name}");
        }

        return args[index + 1];
    }
}

internal sealed record ReverseClientCase(
    string Name,
    ushort EventType,
    string TransactionUid,
    string[] SuccessInstances,
    string[] FailedInstances,
    ushort FailureReason,
    string? ExpectedRoleFailure,
    bool FingerprintMismatch)
{
    public static ReverseClientCase ByName(string name) => name switch
    {
        "positive" => new ReverseClientCase(
            name,
            EventType: 1,
            ReversePoc.TransactionUid,
            ReversePoc.SuccessInstances,
            Array.Empty<string>(),
            FailureReason: 0,
            ExpectedRoleFailure: null,
            FingerprintMismatch: false),
        "event2" => new ReverseClientCase(
            name,
            EventType: 2,
            ReversePoc.TransactionUid,
            new[] { ReversePoc.SuccessInstances[0] },
            new[] { ReversePoc.SuccessInstances[1] },
            FailureReason: 0x0112,
            ExpectedRoleFailure: null,
            FingerprintMismatch: false),
        "expect-role-00" => new ReverseClientCase(
            name,
            EventType: 1,
            ReversePoc.TransactionUid,
            ReversePoc.SuccessInstances,
            Array.Empty<string>(),
            FailureReason: 0,
            ExpectedRoleFailure: "00",
            FingerprintMismatch: false),
        "expect-role-10" => new ReverseClientCase(
            name,
            EventType: 1,
            ReversePoc.TransactionUid,
            ReversePoc.SuccessInstances,
            Array.Empty<string>(),
            FailureReason: 0,
            ExpectedRoleFailure: "10",
            FingerprintMismatch: false),
        "fingerprint-mismatch" => new ReverseClientCase(
            name,
            EventType: 1,
            ReversePoc.TransactionUid,
            ReversePoc.SuccessInstances,
            Array.Empty<string>(),
            FailureReason: 0,
            ExpectedRoleFailure: null,
            FingerprintMismatch: true),
        _ => throw new ArgumentException($"unknown reverse case: {name}"),
    };
}

internal sealed class Sp0AGatewayScp : DicomService, IDicomServiceProvider, IDicomNServiceProvider
{
    public Sp0AGatewayScp(INetworkStream stream, Encoding fallbackEncoding, ILogger log, DicomServiceDependencies dependencies)
        : base(stream, fallbackEncoding, log, dependencies)
    {
    }

    public async Task OnReceiveAssociationRequestAsync(DicomAssociation association)
    {
        var scContext = association.PresentationContexts.FirstOrDefault(
            context => context.AbstractSyntax == DicomUID.StorageCommitmentPushModel);
        var aeMatch = association.CallingAE == ReversePoc.CallingAe && association.CalledAE == ReversePoc.CalledAe;
        var rqRoleAccepted = scContext is not null && scContext.UserRole == false && scContext.ProviderRole == true;
        ReverseLog.Write(
            "GW",
            $"GATEWAY_ASSOC_RQ callingAE={association.CallingAE} calledAE={association.CalledAE} " +
            $"expectedCallingAE={ReversePoc.CallingAe} expectedCalledAE={ReversePoc.CalledAe} aeMatch={aeMatch} " +
            $"pcs={association.PresentationContexts.Count} rqRole=(scu={ReversePoc.RoleText(scContext?.UserRole)}," +
            $"scp={ReversePoc.RoleText(scContext?.ProviderRole)}) expectedRqRole=(scu=0,scp=1) " +
            $"roleMatch={rqRoleAccepted}");

        if (scContext is null || !aeMatch || !rqRoleAccepted)
        {
            ReverseLog.Write(
                "GW",
                $"GATEWAY_ASSOC_REJECT reason={(scContext is null ? "no-sc-presentation-context" : !aeMatch ? "ae-mismatch" : "rq-role-selection-not-(0,1)")}");
            await SendAssociationRejectAsync(
                DicomRejectResult.Permanent,
                DicomRejectSource.ServiceProviderACSE,
                DicomRejectReason.NoReasonGiven);
            return;
        }

        scContext.AcceptTransferSyntaxes(
            DicomTransferSyntax.ExplicitVRLittleEndian,
            DicomTransferSyntax.ImplicitVRLittleEndian);
        ReverseLog.Write(
            "GW",
            $"GATEWAY_PC_ACCEPTED id={scContext.ID} abstract={scContext.AbstractSyntax.UID} " +
            $"acceptedTransferSyntax={scContext.AcceptedTransferSyntax?.UID.UID ?? "none"} " +
            $"rqRole=(scu={ReversePoc.RoleText(scContext.UserRole)},scp={ReversePoc.RoleText(scContext.ProviderRole)})");

        var mode = GatewayRuntime.AcRoleMode;
        switch (mode)
        {
            case "00":
                ForceRole(scContext, userRole: false, providerRole: false);
                break;
            case "10":
                ForceRole(scContext, userRole: true, providerRole: false);
                break;
            case "ok":
                break;
        }

        ReverseLog.Write(
            "GW",
            $"GATEWAY_AC_ROLE mode={mode} acRole=(scu={ReversePoc.RoleText(scContext.UserRole)}," +
            $"scp={ReversePoc.RoleText(scContext.ProviderRole)})");
        await SendAssociationAcceptAsync(association);
        ReverseLog.Write(
            "GW",
            $"GATEWAY_ASSOC_DECISION=accept mode={mode} acRole=(scu={ReversePoc.RoleText(scContext.UserRole)}," +
            $"scp={ReversePoc.RoleText(scContext.ProviderRole)})");
    }

    public Task<DicomNEventReportResponse> OnNEventReportRequestAsync(DicomNEventReportRequest request)
    {
        var status = ValidateEventReport(request, out var detail);
        ReverseLog.Write(
            "GW",
            $"GATEWAY_NEVENT_RQ messageId={request.MessageID} " +
            $"libraryParsedCommandField=0x{ReversePoc.ReadUshort(request.Command, DicomTag.CommandField):X4} " +
            $"libraryParsedCommandDataSetType=0x{ReversePoc.ReadUshort(request.Command, DicomTag.CommandDataSetType):X4} " +
            $"affectedSOPClass={request.SOPClassUID.UID} affectedSOPInstance={request.SOPInstanceUID.UID} " +
            $"eventTypeId={request.EventTypeID} hasDataset={request.Dataset is not null} " +
            $"committedAtUtc={DateTimeOffset.UtcNow:O}");
        ReverseLog.Write(
            "GW",
            $"GATEWAY_NEVENT_VALIDATION status=0x{status.Code:X4} detail={detail}");

        var response = new DicomNEventReportResponse(request, status);
        ReverseLog.Write(
            "GW",
            $"GATEWAY_NEVENT_RSP_CONSTRUCTED commandField=0x{ReversePoc.ReadUshort(response.Command, DicomTag.CommandField):X4} " +
            $"messageIdRespondedTo={ReversePoc.ReadUshort(response.Command, DicomTag.MessageIDBeingRespondedTo)} " +
            $"commandDataSetType=0x{ReversePoc.ReadUshort(response.Command, DicomTag.CommandDataSetType):X4} " +
            $"status=0x{ReversePoc.ReadUshort(response.Command, DicomTag.Status):X4} " +
            $"eventTypeId={response.EventTypeID} affectedSOPClass={response.SOPClassUID.UID} " +
            $"affectedSOPInstance={response.SOPInstanceUID.UID} hasDataset={response.Dataset is not null}");
        return Task.FromResult(response);
    }

    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason) =>
        ReverseLog.Write("GW", $"GATEWAY_ABORT source={source} reason={reason}");

    public void OnConnectionClosed(Exception exception) =>
        ReverseLog.Write("GW", $"GATEWAY_CONNECTION_CLOSED error={exception?.GetType().Name ?? "none"}");

    public Task<DicomNCreateResponse> OnNCreateRequestAsync(DicomNCreateRequest request) => throw new NotSupportedException();
    public Task<DicomNDeleteResponse> OnNDeleteRequestAsync(DicomNDeleteRequest request) => throw new NotSupportedException();
    public Task<DicomNActionResponse> OnNActionRequestAsync(DicomNActionRequest request) => throw new NotSupportedException();
    public Task<DicomNGetResponse> OnNGetRequestAsync(DicomNGetRequest request) => throw new NotSupportedException();
    public Task<DicomNSetResponse> OnNSetRequestAsync(DicomNSetRequest request) => throw new NotSupportedException();

    private static void ForceRole(DicomPresentationContext context, bool userRole, bool providerRole)
    {
        var type = typeof(DicomPresentationContext);
        type.GetProperty(nameof(DicomPresentationContext.UserRole))!.SetValue(context, (bool?)userRole);
        type.GetProperty(nameof(DicomPresentationContext.ProviderRole))!.SetValue(context, (bool?)providerRole);
    }

    private static DicomStatus ValidateEventReport(DicomNEventReportRequest request, out string detail)
    {
        if (request.SOPClassUID != DicomUID.StorageCommitmentPushModel)
        {
            detail = "affected-sop-class-not-supported";
            return DicomStatus.NoSuchSOPClass;
        }

        if (request.SOPInstanceUID != DicomUID.StorageCommitmentPushModelInstance)
        {
            detail = "affected-sop-instance-not-well-known";
            return DicomStatus.ClassInstanceConflict;
        }

        if (request.EventTypeID is not (1 or 2))
        {
            detail = $"event-type-id-invalid:{request.EventTypeID}";
            return DicomStatus.InvalidArgumentValue;
        }

        var dataset = request.Dataset;
        if (dataset is null)
        {
            detail = "missing-event-information-dataset";
            return DicomStatus.InvalidArgumentValue;
        }

        if (dataset.Contains(DicomTag.RetrieveAETitle) ||
            dataset.Contains(DicomTag.StorageMediaFileSetID) ||
            dataset.Contains(DicomTag.StorageMediaFileSetUID))
        {
            detail = "type3-locator-attribute-present";
            return DicomStatus.InvalidArgumentValue;
        }

        if (!dataset.TryGetSingleValue(DicomTag.TransactionUID, out string transactionUid) ||
            string.IsNullOrWhiteSpace(transactionUid))
        {
            detail = "missing-transaction-uid";
            return DicomStatus.InvalidArgumentValue;
        }

        var hasReferenced = dataset.TryGetSequence(DicomTag.ReferencedSOPSequence, out var referencedSequence);
        var hasFailed = dataset.TryGetSequence(DicomTag.FailedSOPSequence, out var failedSequence);
        if (request.EventTypeID == 1)
        {
            if (hasFailed)
            {
                detail = "event1-must-not-contain-failed-sop-sequence";
                return DicomStatus.InvalidArgumentValue;
            }

            if (!hasReferenced || referencedSequence.Items.Count == 0)
            {
                detail = "event1-missing-or-empty-referenced-sop-sequence";
                return DicomStatus.InvalidArgumentValue;
            }
        }
        else
        {
            if (!hasFailed || failedSequence.Items.Count == 0)
            {
                detail = "event2-missing-or-empty-failed-sop-sequence";
                return DicomStatus.InvalidArgumentValue;
            }

            if (hasReferenced && referencedSequence.Items.Count == 0)
            {
                detail = "event2-referenced-sop-sequence-present-but-empty";
                return DicomStatus.InvalidArgumentValue;
            }
        }

        var referencedInstances = new HashSet<string>(StringComparer.Ordinal);
        if (hasReferenced)
        {
            foreach (var item in referencedSequence.Items)
            {
                if (!item.TryGetSingleValue(DicomTag.ReferencedSOPClassUID, out string itemClass) ||
                    string.IsNullOrWhiteSpace(itemClass) ||
                    !item.TryGetSingleValue(DicomTag.ReferencedSOPInstanceUID, out string itemInstance) ||
                    string.IsNullOrWhiteSpace(itemInstance))
                {
                    detail = "referenced-item-missing-class-or-instance";
                    return DicomStatus.InvalidArgumentValue;
                }

                if (!referencedInstances.Add(itemInstance))
                {
                    detail = $"duplicate-referenced-instance:{itemInstance}";
                    return DicomStatus.InvalidArgumentValue;
                }
            }
        }

        var failedInstances = new HashSet<string>(StringComparer.Ordinal);
        var failureReasons = new List<ushort>();
        if (hasFailed)
        {
            foreach (var item in failedSequence.Items)
            {
                if (!item.TryGetSingleValue(DicomTag.ReferencedSOPClassUID, out string itemClass) ||
                    string.IsNullOrWhiteSpace(itemClass) ||
                    !item.TryGetSingleValue(DicomTag.ReferencedSOPInstanceUID, out string itemInstance) ||
                    string.IsNullOrWhiteSpace(itemInstance))
                {
                    detail = "failed-item-missing-class-or-instance";
                    return DicomStatus.InvalidArgumentValue;
                }

                if (!item.TryGetSingleValue(DicomTag.FailureReason, out ushort reason))
                {
                    detail = $"failed-item-missing-failure-reason:{itemInstance}";
                    return DicomStatus.InvalidArgumentValue;
                }

                // 按设计 §5.3 兼容策略：不因未知整数值拒绝整份事件，仅原样记录 US 值。
                if (!failedInstances.Add(itemInstance))
                {
                    detail = $"duplicate-failed-instance:{itemInstance}";
                    return DicomStatus.InvalidArgumentValue;
                }

                failureReasons.Add(reason);
            }
        }

        if (referencedInstances.Overlaps(failedInstances))
        {
            detail = "referenced-and-failed-sequences-overlap";
            return DicomStatus.InvalidArgumentValue;
        }

        var instanceSet = referencedInstances.Concat(failedInstances).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        detail = $"transactionUid={transactionUid} eventTypeId={request.EventTypeID} " +
            $"referencedCount={referencedInstances.Count} failedCount={failedInstances.Count} " +
            $"failureReasons=[{string.Join(",", failureReasons.Select(r => $"0x{r:X4}"))}] " +
            $"disjoint=True instanceSet=[{string.Join(",", instanceSet)}] referencedSequencePresent={hasReferenced}";
        return DicomStatus.Success;
    }
}
