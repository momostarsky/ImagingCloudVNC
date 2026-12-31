using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using FellowOakDicom;
using FellowOakDicom.Network;
using FellowOakDicom.Network.Tls;
using Microsoft.Extensions.Logging;

namespace CloudVNA.Spike.Sp0D;

internal sealed class BindingEntry
{
    public string PrincipalId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string CallingAe { get; set; } = "";
    public string CertSha256 { get; set; } = "";
    public string CertSubject { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

internal sealed class BindingsFile
{
    public int SchemaVersion { get; set; }
    public List<BindingEntry> Bindings { get; set; } = new();
}

internal sealed class UserIdentityEntry
{
    public string Username { get; set; } = "";
    public string Passcode { get; set; } = "";
}

internal sealed class JwtPolicy
{
    public string Issuer { get; set; } = "";
    public string Audience { get; set; } = "";
    public string HmacKeyHex { get; set; } = "";
    public int ClockSkewSeconds { get; set; } = 30;
    public string Subject { get; set; } = "";
}

internal sealed class IdentityPolicy
{
    public int SchemaVersion { get; set; }
    public List<string> AllowedIdentityTypes { get; set; } = new();
    public List<UserIdentityEntry> Users { get; set; } = new();
    public JwtPolicy Jwt { get; set; } = new();
    public bool AllowDeviceCertOnly { get; set; } = true;
}

internal sealed class TlsConnectionRecord
{
    public string HandshakeId { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string RemoteAddress { get; set; } = "";
    public int RemotePort { get; set; }
    public string Protocol { get; set; } = "";
    public string Cipher { get; set; } = "";
    public string ClientCertFingerprintSha256 { get; set; } = "";
    public string ClientCertSubject { get; set; } = "";
    public bool ClientCertTrusted { get; set; }
    public string Outcome { get; set; } = "";
    public DateTimeOffset AtUtc { get; set; } = DateTimeOffset.UtcNow;
}

internal static class Sp0dLog
{
    private static readonly object Gate = new();
    private static string? _path;

    public static void Init(string? path) => _path = path;

    public static void Write(string component, string @event, object payload)
    {
        var record = new Dictionary<string, object?>
        {
            ["tsUtc"] = DateTimeOffset.UtcNow.ToString("o"),
            ["component"] = component,
            ["event"] = @event,
            ["payload"] = payload,
        };
        var json = JsonSerializer.Serialize(record);
        lock (Gate)
        {
            if (!string.IsNullOrEmpty(_path))
            {
                File.AppendAllText(_path, json + "\n", new UTF8Encoding(false));
            }
            else
            {
                Console.WriteLine(json);
            }
        }
    }
}

internal sealed class Sp0dTlsAcceptor : ITlsAcceptor
{
    private readonly X509Certificate2 _serverCertificate;
    private readonly X509Certificate2 _caCertificate;
    private readonly ConcurrentDictionary<int, TlsConnectionRecord> _connections = new();
    private readonly ConcurrentDictionary<string, TlsConnectionRecord> _byHandshakeId = new();

    public Sp0dTlsAcceptor(X509Certificate2 serverCertificate, X509Certificate2 caCertificate)
    {
        _serverCertificate = serverCertificate;
        _caCertificate = caCertificate;
    }

    public TlsConnectionRecord? Find(int remotePort) => _connections.TryGetValue(remotePort, out var record) ? record : null;

    public TlsConnectionRecord? FindByHandshakeId(string id) => _byHandshakeId.TryGetValue(id, out var record) ? record : null;

    public Stream AcceptTls(Stream encryptedStream, string remoteAddress, int localPort)
    {
        var record = new TlsConnectionRecord { RemoteAddress = remoteAddress };
        if (encryptedStream is NetworkStream networkStream &&
            networkStream.Socket.RemoteEndPoint is IPEndPoint endpoint)
        {
            record.RemotePort = endpoint.Port;
        }

        string validationDetail = "none";
        X509Certificate? clientCert = null;
        var ssl = new SslStream(
            encryptedStream,
            leaveInnerStreamOpen: false,
            userCertificateValidationCallback: (_, certificate, _, _) =>
            {
                if (certificate is null)
                {
                    validationDetail = "missing-client-certificate";
                    record.Outcome = "rejected-missing-client-certificate";
                    return false;
                }

                clientCert = certificate;
                var candidate = certificate as X509Certificate2 ?? new X509Certificate2(certificate);
                var trusted = ValidateChain(candidate, _caCertificate);
                validationDetail = trusted ? "trusted-client-certificate" : "untrusted-client-certificate";
                record.ClientCertTrusted = trusted;
                record.ClientCertFingerprintSha256 = CertFingerprint(candidate);
                record.Outcome = trusted ? "handshake-success" : "rejected-untrusted-client-certificate";
                return trusted;
            });

        try
        {
            ssl.AuthenticateAsServer(
                _serverCertificate,
                clientCertificateRequired: true,
                enabledSslProtocols: SslProtocols.Tls12 | SslProtocols.Tls13,
                checkCertificateRevocation: false);
        }
        catch (Exception ex)
        {
            record.Outcome = string.IsNullOrEmpty(record.Outcome) ? "handshake-failed" : record.Outcome;
            Sp0dLog.Write("server-tls", "tls_handshake", new
            {
                handshakeId = record.HandshakeId,
                remoteAddress = record.RemoteAddress,
                remotePort = record.RemotePort,
                localPort,
                outcome = record.Outcome,
                validationDetail,
                clientCertFingerprintSha256 = record.ClientCertFingerprintSha256,
                clientCertSubject = record.ClientCertSubject,
                clientCertTrusted = record.ClientCertTrusted,
                error = ex.GetType().Name,
            });
            throw;
        }

        var remoteCert = ssl.RemoteCertificate is null ? null : new X509Certificate2(ssl.RemoteCertificate);
        if (remoteCert is not null)
        {
            clientCert ??= remoteCert;
            record.ClientCertFingerprintSha256 = CertFingerprint(remoteCert);
            record.ClientCertSubject = remoteCert.Subject;
            record.ClientCertTrusted = ValidateChain(remoteCert, _caCertificate);
        }
        record.Protocol = ssl.SslProtocol.ToString();
        record.Cipher = ssl.NegotiatedCipherSuite.ToString();

        if (record.RemotePort > 0)
        {
            _connections[record.RemotePort] = record;
        }
        _byHandshakeId[record.HandshakeId] = record;

        Sp0dLog.Write("server-tls", "tls_handshake", new
        {
            handshakeId = record.HandshakeId,
            remoteAddress = record.RemoteAddress,
            remotePort = record.RemotePort,
            localPort,
            outcome = record.Outcome,
            validationDetail,
            protocol = record.Protocol,
            cipher = record.Cipher,
            clientCertFingerprintSha256 = record.ClientCertFingerprintSha256,
            clientCertSubject = record.ClientCertSubject,
            clientCertTrusted = record.ClientCertTrusted,
        });
        return ssl;
    }

    public static bool ValidateChain(X509Certificate2 certificate, X509Certificate2 caCertificate)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(caCertificate);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
        return chain.Build(certificate);
    }

    public static string CertFingerprint(X509Certificate2 certificate)
        => Convert.ToHexString(SHA256.HashData(certificate.RawData));
}

internal sealed class QrStudy
{
    public string StudyInstanceUid { get; init; } = "";
    public string PatientId { get; init; } = "";
    public string PatientName { get; init; } = "";
    public string AccessionNumber { get; init; } = "";
    public string StudyDate { get; init; } = "";
    public string Modality { get; init; } = "";
    public string SeriesInstanceUid { get; init; } = "";
    public string SeriesDescription { get; init; } = "";
    public List<QrInstance> Instances { get; init; } = new();

    public DicomDataset CreateStudyResult()
    {
        var ds = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.SpecificCharacterSet, "ISO_IR 100" },
            { DicomTag.PatientID, PatientId },
            { DicomTag.PatientName, PatientName },
            { DicomTag.PatientBirthDate, "19900101" },
            { DicomTag.PatientSex, "O" },
            { DicomTag.StudyInstanceUID, StudyInstanceUid },
            { DicomTag.StudyDate, StudyDate },
            { DicomTag.StudyTime, "120000" },
            { DicomTag.AccessionNumber, AccessionNumber },
            { DicomTag.StudyID, "SP0D" },
            { DicomTag.StudyDescription, Modality + " SP0D synthetic study" },
            { DicomTag.ModalitiesInStudy, Modality },
            { DicomTag.NumberOfStudyRelatedSeries, 1 },
            { DicomTag.NumberOfStudyRelatedInstances, Instances.Count },
            { DicomTag.QueryRetrieveLevel, "STUDY" },
        };
        return ds;
    }
}

internal sealed class QrInstance
{
    public string SopClassUid { get; init; } = "";
    public string SopInstanceUid { get; init; } = "";
    public string SeriesInstanceUid { get; init; } = "";
    public string StudyInstanceUid { get; init; } = "";
    public string Modality { get; init; } = "";
    public int InstanceNumber { get; init; }
    public DicomFile File { get; set; } = null!;
}

internal static class QrFixtures
{
    public const string CtStudyUid = "1.2.826.0.1.3680043.10.999.3.1.1";
    public const string MrStudyUid = "1.2.826.0.1.3680043.10.999.3.2.1";

    public static List<QrStudy> Build()
    {
        var ct = CreateStudy(
            studyUid: CtStudyUid,
            patientId: "SP0D-P001",
            patientName: "SP0D^CT^SYNTHETIC",
            accession: "SP0D-ACC-001",
            modality: "CT",
            sopClassUid: DicomUID.CTImageStorage.UID,
            pixelBase: 100);
        var mr = CreateStudy(
            studyUid: MrStudyUid,
            patientId: "SP0D-P002",
            patientName: "SP0D^MR^SYNTHETIC",
            accession: "SP0D-ACC-002",
            modality: "MR",
            sopClassUid: DicomUID.MRImageStorage.UID,
            pixelBase: 300);
        return new List<QrStudy> { ct, mr };
    }

    private static QrStudy CreateStudy(
        string studyUid, string patientId, string patientName, string accession,
        string modality, string sopClassUid, int pixelBase)
    {
        var seriesUid = studyUid + ".1";
        var instances = new List<QrInstance>();
        for (var i = 1; i <= 2; i++)
        {
            var sopInstanceUid = $"{seriesUid}.{i}";
            var instance = new QrInstance
            {
                SopClassUid = sopClassUid,
                SopInstanceUid = sopInstanceUid,
                SeriesInstanceUid = seriesUid,
                StudyInstanceUid = studyUid,
                Modality = modality,
                InstanceNumber = i,
            };
            instance.File = CreateDicomFile(studyUid, seriesUid, sopClassUid, sopInstanceUid, patientId, patientName, accession, modality, i, pixelBase);
            instances.Add(instance);
        }

        return new QrStudy
        {
            StudyInstanceUid = studyUid,
            PatientId = patientId,
            PatientName = patientName,
            AccessionNumber = accession,
            StudyDate = "20261231",
            Modality = modality,
            SeriesInstanceUid = seriesUid,
            SeriesDescription = modality + " SP0D synthetic series",
            Instances = instances,
        };
    }

    private static DicomFile CreateDicomFile(
        string studyUid, string seriesUid, string sopClassUid, string sopInstanceUid,
        string patientId, string patientName, string accession, string modality,
        int instanceNumber, int pixelBase)
    {
        const int rows = 64;
        const int columns = 64;
        var dataset = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            { DicomTag.SpecificCharacterSet, "ISO_IR 100" },
            { DicomTag.SOPClassUID, sopClassUid },
            { DicomTag.SOPInstanceUID, sopInstanceUid },
            { DicomTag.StudyInstanceUID, studyUid },
            { DicomTag.SeriesInstanceUID, seriesUid },
            { DicomTag.PatientID, patientId },
            { DicomTag.PatientName, patientName },
            { DicomTag.PatientBirthDate, "19900101" },
            { DicomTag.PatientSex, "O" },
            { DicomTag.StudyDate, "20261231" },
            { DicomTag.StudyTime, "120000" },
            { DicomTag.SeriesDate, "20261231" },
            { DicomTag.SeriesTime, "120000" },
            { DicomTag.AccessionNumber, accession },
            { DicomTag.Modality, modality },
            { DicomTag.SeriesNumber, 1 },
            { DicomTag.SeriesDescription, modality + " SP0D synthetic series" },
            { DicomTag.InstanceNumber, instanceNumber },
            { DicomTag.ImageType, new[] { "ORIGINAL", "PRIMARY", "OTHER" } },
            { DicomTag.Rows, (ushort)rows },
            { DicomTag.Columns, (ushort)columns },
            { DicomTag.BitsAllocated, (ushort)16 },
            { DicomTag.BitsStored, (ushort)12 },
            { DicomTag.HighBit, (ushort)11 },
            { DicomTag.PixelRepresentation, (ushort)0 },
            { DicomTag.SamplesPerPixel, (ushort)1 },
            { DicomTag.PhotometricInterpretation, "MONOCHROME2" },
            { DicomTag.RescaleIntercept, "0" },
            { DicomTag.RescaleSlope, "1" },
        };

        var pixels = new ushort[rows * columns];
        for (var y = 0; y < rows; y++)
        {
            for (var x = 0; x < columns; x++)
            {
                pixels[y * columns + x] = (ushort)(pixelBase + x + y + instanceNumber * 7);
            }
        }

        dataset.Add(new DicomOtherWord(DicomTag.PixelData, pixels));
        return new DicomFile(dataset);
    }
}
