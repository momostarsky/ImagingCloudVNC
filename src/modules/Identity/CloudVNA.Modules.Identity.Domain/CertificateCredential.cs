using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Identity.Domain;

public enum CertificateStatus
{
    PendingActivation,
    Active,
    Revoked,
    Expired,
    Superseded,
}

/// <summary>
/// Gateway 机器证书凭证：仅保存公开证书 DER 与 SHA-256 指纹，绝不保存私钥；
/// 初始状态 PendingActivation，首次有效 mTLS 激活后转 Active；支持吊销与轮换重叠窗口。
/// </summary>
public sealed class CertificateCredential : TenantScopedEntity
{
    private CertificateCredential()
    {
    }

    public CertificateCredential(
        Guid tenantId,
        Guid id,
        Guid gatewayId,
        byte[] certificateDer,
        DateTimeOffset createdAt,
        Guid? supersedesCredentialId = null,
        DateTimeOffset? overlapUntil = null) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id 不能为空。", nameof(id));
        if (gatewayId == Guid.Empty) throw new ArgumentException("GatewayId 不能为空。", nameof(gatewayId));
        if (certificateDer is null || certificateDer.Length == 0)
            throw new ArgumentException("CertificateDer 不能为空。", nameof(certificateDer));

        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadCertificate(certificateDer);
        }
        catch (CryptographicException exception)
        {
            throw new ArgumentException("CertificateDer 不是合法 X.509 证书。", nameof(certificateDer), exception);
        }

        using (certificate)
        {
            var notBefore = new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero);
            var notAfter = new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero);
            if (notAfter <= notBefore)
                throw new ArgumentException("证书有效期非法。", nameof(certificateDer));
            if (overlapUntil.HasValue && overlapUntil.Value > notAfter)
                throw new ArgumentOutOfRangeException(nameof(overlapUntil), "overlapUntil 不得超过证书 NotAfter。");

            Id = id;
            GatewayId = gatewayId;
            CertificateDer = certificateDer.ToArray();
            DerSha256 = Convert.ToHexString(SHA256.HashData(certificateDer)).ToLowerInvariant();
            SerialNumber = certificate.SerialNumber.ToLowerInvariant();
            IssuerDn = certificate.Issuer;
            SubjectDn = certificate.Subject;
            NotBefore = notBefore;
            NotAfter = notAfter;
            Status = CertificateStatus.PendingActivation;
            CreatedAt = createdAt;
            SupersedesCredentialId = supersedesCredentialId;
            OverlapUntil = overlapUntil;
        }
    }

    public Guid Id { get; private set; }

    public Guid GatewayId { get; private set; }

    public byte[] CertificateDer { get; private set; } = [];

    public string DerSha256 { get; private set; } = string.Empty;

    public string SerialNumber { get; private set; } = string.Empty;

    public string IssuerDn { get; private set; } = string.Empty;

    public string SubjectDn { get; private set; } = string.Empty;

    public DateTimeOffset NotBefore { get; private set; }

    public DateTimeOffset NotAfter { get; private set; }

    public CertificateStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ActivatedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? RevocationReason { get; private set; }

    public Guid? SupersedesCredentialId { get; private set; }

    public DateTimeOffset? OverlapUntil { get; private set; }

    public bool IsExpired(DateTimeOffset now) => NotAfter <= now;

    public bool IsUsable(DateTimeOffset now) =>
        Status == CertificateStatus.Active
        && now >= NotBefore
        && now < NotAfter
        && (!OverlapUntil.HasValue || now < OverlapUntil.Value);

    public void Activate(DateTimeOffset now)
    {
        if (Status != CertificateStatus.PendingActivation)
            throw new InvalidOperationException("只有 PendingActivation 证书可以激活。");
        if (now >= NotAfter)
            throw new InvalidOperationException("证书已过期，不能激活。");
        if (now < NotBefore)
            throw new InvalidOperationException("证书尚未生效，不能激活。");
        Status = CertificateStatus.Active;
        ActivatedAt = now;
    }

    public void Revoke(DateTimeOffset now, string reason)
    {
        if (Status == CertificateStatus.Revoked)
            throw new InvalidOperationException("证书已吊销。");
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 128)
            throw new ArgumentException("吊销原因必须为 1-128 位非空字符串。", nameof(reason));
        Status = CertificateStatus.Revoked;
        RevokedAt = now;
        RevocationReason = reason.Trim();
    }

    public void MarkSuperseded(DateTimeOffset now)
    {
        if (Status is not (CertificateStatus.Active or CertificateStatus.PendingActivation))
            throw new InvalidOperationException("只有 Active/PendingActivation 证书可以标记为已替代。");
        Status = CertificateStatus.Superseded;
        if (!OverlapUntil.HasValue || OverlapUntil.Value > now)
        {
            OverlapUntil = now;
        }
    }

    public void SetOverlapUntil(DateTimeOffset overlapUntil)
    {
        if (overlapUntil > NotAfter)
            throw new ArgumentOutOfRangeException(nameof(overlapUntil), "overlapUntil 不得超过 NotAfter。");
        OverlapUntil = overlapUntil;
    }
}
