using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using CloudVNA.Spike.Sp0D;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

if (args.Length == 0)
{
    var assembly = typeof(DicomUID).Assembly;
    Console.WriteLine("spike=sp0-d-qr");
    Console.WriteLine($"fo-dicom-assembly-version={assembly.GetName().Version}");
    Console.WriteLine($"fo-dicom-informational-version={assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion}");
    Console.WriteLine($"fo-dicom-user-identity-types={string.Join(",", Enum.GetNames<DicomUserIdentityType>())}");
    return 0;
}

new DicomSetupBuilder()
    .RegisterServices(s => s.AddFellowOakDicom())
    .Build();

try
{
    return args[0] switch
    {
        "server" => await RunServerAsync(args),
        "client" => await RunClientAsync(args),
        _ => throw new ArgumentException($"unknown mode: {args[0]}"),
    };
}
catch (Exception ex)
{
    Console.Error.WriteLine($"SP0D_ERROR type={ex.GetType().Name} message={ex.Message}");
    Console.Error.WriteLine(ex.ToString());
    return 2;
}

static async Task<int> RunServerAsync(string[] args)
{
    var fixtures = RequiredArg(args, "--fixtures");
    var logFile = RequiredArg(args, "--log-file");
    Sp0dLog.Init(logFile);
    var host = OptionalArg(args, "--host") ?? "127.0.0.1";
    var port = int.Parse(OptionalArg(args, "--port") ?? "11112");
    var calledAe = OptionalArg(args, "--called-ae") ?? "CVNA_QR_SCP";
    var requireUserIdentity = args.Contains("--require-user-identity");

    var serverCert = LoadPemCertificate(Path.Combine(fixtures, "server.crt"), Path.Combine(fixtures, "server.key"));
    var caCert = X509CertificateLoader.LoadCertificateFromFile(Path.Combine(fixtures, "ca.crt"));
    var acceptor = new Sp0dTlsAcceptor(serverCert, caCert);
    var options = new ServerOptions
    {
        Host = host,
        Port = port,
        FixturesDir = fixtures,
        LogFile = logFile,
        RequireUserIdentity = requireUserIdentity,
        CalledAe = calledAe,
    };
    QrRuntime.Initialize(options, acceptor);

    using var server = DicomServerFactory.Create<Sp0dScp>(
        host, port, acceptor, Encoding.UTF8, NullLogger.Instance, null!, _ => { });
    var actualPort = server.Port;
    Console.WriteLine($"SP0D_SERVER_READY host={host} port={actualPort} calledAe={calledAe} requireUserIdentity={requireUserIdentity}");
    Console.Out.Flush();
    Sp0dLog.Write("server", "server_ready", new
    {
        host,
        port = actualPort,
        calledAe,
        requireUserIdentity,
        fixtures,
        serverCertFingerprintSha256 = Sp0dTlsAcceptor.CertFingerprint(serverCert),
        caFingerprintSha256 = Sp0dTlsAcceptor.CertFingerprint(caCert),
        studies = QrRuntime.Studies.Select(s => new
        {
            studyInstanceUid = s.StudyInstanceUid,
            patientId = s.PatientId,
            modality = s.Modality,
            instances = s.Instances.Count,
            instanceUids = s.Instances.Select(i => i.SopInstanceUid).ToArray(),
        }).ToArray(),
    });

    await Task.Delay(Timeout.InfiniteTimeSpan);
    return 0;
}

static async Task<int> RunClientAsync(string[] args)
{
    var fixtures = RequiredArg(args, "--fixtures");
    var scenario = RequiredArg(args, "--scenario");
    var logFile = RequiredArg(args, "--log-file");
    Sp0dLog.Init(logFile);
    var options = new ClientOptions
    {
        Host = OptionalArg(args, "--host") ?? "127.0.0.1",
        Port = int.Parse(OptionalArg(args, "--port") ?? "11112"),
        FixturesDir = fixtures,
        Scenario = scenario,
        CallingAe = OptionalArg(args, "--calling-ae") ?? "SP0D_SCU_01",
        CalledAe = OptionalArg(args, "--called-ae") ?? "CVNA_QR_SCP",
    };
    return await ClientRunner.RunAsync(options);
}

static X509Certificate2 LoadPemCertificate(string certPath, string keyPath)
{
    var pem = X509Certificate2.CreateFromPemFile(certPath, keyPath);
    return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);
}

static string RequiredArg(string[] args, string name)
    => OptionalArg(args, name) ?? throw new ArgumentException($"missing {name}");

static string? OptionalArg(string[] args, string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
