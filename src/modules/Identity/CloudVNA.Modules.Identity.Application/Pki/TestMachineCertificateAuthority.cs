using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CloudVNA.Modules.Identity.Domain;

namespace CloudVNA.Modules.Identity.Application.Pki;

public sealed record IssuedCertificate(
    byte[] LeafCertificateDer,
    IReadOnlyList<byte[]> ChainDer,
    string SerialNumber,
    string IssuerDn,
    string SubjectDn,
    string DerSha256,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter);

public interface IMachineCertificateAuthority
{
    Task<IssuedCertificate> SignAsync(
        ValidatedCsr csr,
        DateTimeOffset now,
        TimeSpan validity,
        CancellationToken cancellationToken = default);

    byte[] GetRootCertificateDer();
}

/// <summary>
/// 本地等价测试 Machine CA：根 CA 私钥仅存在于进程内存（不落盘/不入库/不写日志），
/// 仅对外暴露公开根证书与签发方法；生产环境应由 HSM/KMS/离线 CA 托管私钥并替换此适配器。
/// </summary>
public sealed class TestMachineCertificateAuthority : IMachineCertificateAuthority, IDisposable
{
    private readonly RSA _rootKey;
    private readonly X509Certificate2 _rootCertificate;
    private readonly object _signGate = new();
    private readonly byte[] _rootPublicDer;

    public TestMachineCertificateAuthority(string commonName = "CloudVNA Local Test Machine Root CA")
    {
        _rootKey = RSA.Create(3072);
        var request = new CertificateRequest(
            $"CN={commonName}, O=CloudVNA Local Equivalent",
            _rootKey,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        var notBefore = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var notAfter = new DateTimeOffset(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _rootCertificate = request.CreateSelfSigned(notBefore, notAfter);
        _rootPublicDer = _rootCertificate.Export(X509ContentType.Cert);
    }

    public byte[] GetRootCertificateDer() => _rootPublicDer.ToArray();

    public Task<IssuedCertificate> SignAsync(
        ValidatedCsr csr,
        DateTimeOffset now,
        TimeSpan validity,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(csr);
        if (validity <= TimeSpan.Zero || validity > TimeSpan.FromDays(825))
            throw new ArgumentOutOfRangeException(nameof(validity), "证书有效期必须在 0-825 天之间。");

        lock (_signGate)
        {
            var csrRequest = CertificateRequest.LoadSigningRequest(
                csr.Der,
                HashAlgorithmName.SHA256,
                CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);
            var serial = new byte[16];
            RandomNumberGenerator.Fill(serial);
            serial[0] &= 0x7F;
            if (serial[0] == 0) serial[0] = 0x01;
            var notBefore = now.AddMinutes(-1);
            var notAfter = now.Add(validity);
            var signatureGenerator = X509SignatureGenerator.CreateForRSA(_rootKey, RSASignaturePadding.Pkcs1);
            using var leaf = csrRequest.Create(_rootCertificate.SubjectName, signatureGenerator, notBefore, notAfter, serial);
            var leafDer = leaf.Export(X509ContentType.Cert);
            var fingerprint = Convert.ToHexString(SHA256.HashData(leafDer)).ToLowerInvariant();
            return Task.FromResult(new IssuedCertificate(
                leafDer,
                [_rootPublicDer.ToArray()],
                leaf.SerialNumber.ToLowerInvariant(),
                _rootCertificate.Subject,
                leaf.Subject,
                fingerprint,
                new DateTimeOffset(leaf.NotBefore.ToUniversalTime(), TimeSpan.Zero),
                new DateTimeOffset(leaf.NotAfter.ToUniversalTime(), TimeSpan.Zero)));
        }
    }

    public void Dispose()
    {
        _rootCertificate.Dispose();
        _rootKey.Dispose();
    }
}

public interface ICertificateCredentialStore
{
    Task AddAsync(CertificateCredential credential, CancellationToken cancellationToken = default);

    Task<CertificateCredential?> FindAsync(Guid tenantId, Guid credentialId, CancellationToken cancellationToken = default);

    Task<CertificateCredential?> FindByDerSha256Async(Guid tenantId, string derSha256, CancellationToken cancellationToken = default);

    Task<CertificateCredential?> FindBySerialAsync(Guid tenantId, string serialNumber, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CertificateCredential>> ListByGatewayAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default);

    Task SaveAsync(CertificateCredential credential, CancellationToken cancellationToken = default);

    /// <summary>原子激活：仅当 PendingActivation 且证书有效时迁移为 Active，返回是否本次完成迁移。</summary>
    Task<CertificateActivationAttempt> TryActivateAtomicAsync(
        Guid tenantId,
        string derSha256,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);
}

public enum CertificateActivationOutcome
{
    Activated,
    AlreadyActive,
    PendingButNotYetValid,
    Expired,
    Revoked,
    NotFound,
}

public sealed record CertificateActivationAttempt(CertificateActivationOutcome Outcome, CertificateCredential? Credential)
{
    public bool Transitioned => Outcome == CertificateActivationOutcome.Activated;
}

/// <summary>内存原子证书凭证存储（单元测试/本地等价）；生产由 CloudVNA.Infrastructure 的 EF 实现替换。</summary>
public sealed class InMemoryCertificateCredentialStore : ICertificateCredentialStore
{
    private readonly Dictionary<(Guid TenantId, Guid Id), CertificateCredential> _credentials = [];
    private readonly object _gate = new();

    public Task AddAsync(CertificateCredential credential, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_credentials.Values.Any(c => c.TenantId == credential.TenantId && c.DerSha256 == credential.DerSha256))
                throw new InvalidOperationException("证书指纹已存在。");
            if (_credentials.Values.Any(c => c.TenantId == credential.TenantId && c.SerialNumber == credential.SerialNumber))
                throw new InvalidOperationException("证书序列号已存在。");
            if (!_credentials.TryAdd((credential.TenantId, credential.Id), credential))
                throw new InvalidOperationException("证书凭证已存在。");
        }

        return Task.CompletedTask;
    }

    public Task<CertificateCredential?> FindAsync(Guid tenantId, Guid credentialId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _credentials.TryGetValue((tenantId, credentialId), out var credential);
            return Task.FromResult(credential);
        }
    }

    public Task<CertificateCredential?> FindByDerSha256Async(Guid tenantId, string derSha256, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var match = _credentials.Values.SingleOrDefault(c => c.TenantId == tenantId && c.DerSha256 == derSha256);
            return Task.FromResult(match);
        }
    }

    public Task<CertificateCredential?> FindBySerialAsync(Guid tenantId, string serialNumber, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var match = _credentials.Values.SingleOrDefault(c => c.TenantId == tenantId && c.SerialNumber == serialNumber);
            return Task.FromResult(match);
        }
    }

    public Task<IReadOnlyList<CertificateCredential>> ListByGatewayAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<CertificateCredential>>(
                _credentials.Values.Where(c => c.TenantId == tenantId && c.GatewayId == gatewayId)
                    .OrderBy(c => c.CreatedAt).ToList());
        }
    }

    public Task SaveAsync(CertificateCredential credential, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_credentials.ContainsKey((credential.TenantId, credential.Id)))
                throw new InvalidOperationException("证书凭证不存在。");
            _credentials[(credential.TenantId, credential.Id)] = credential;
        }

        return Task.CompletedTask;
    }

    public Task<CertificateActivationAttempt> TryActivateAtomicAsync(
        Guid tenantId,
        string derSha256,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var credential = _credentials.Values.SingleOrDefault(c => c.TenantId == tenantId && c.DerSha256 == derSha256);
            if (credential is null)
                return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.NotFound, null));
            switch (credential.Status)
            {
                case CertificateStatus.Active:
                    return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.AlreadyActive, credential));
                case CertificateStatus.Revoked:
                case CertificateStatus.Superseded:
                    return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.Revoked, credential));
                case CertificateStatus.Expired:
                    return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.Expired, credential));
                case CertificateStatus.PendingActivation:
                    if (now >= credential.NotAfter)
                        return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.Expired, credential));
                    if (now < credential.NotBefore)
                        return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.PendingButNotYetValid, credential));
                    credential.Activate(now);
                    return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.Activated, credential));
                default:
                    return Task.FromResult(new CertificateActivationAttempt(CertificateActivationOutcome.NotFound, credential));
            }
        }
    }
}
