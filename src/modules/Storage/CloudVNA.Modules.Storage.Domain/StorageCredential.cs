using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Storage.Domain;

/// <summary>Storage Profile 凭据版本状态：Active（当前主用）、Draining（轮换窗口内仍可用）、Superseded（轮换完成）、Revoked（撤销）。</summary>
public enum CredentialStatus
{
    Active,
    Draining,
    Superseded,
    Revoked,
}

/// <summary>
/// Profile 凭据密文版本实体：仅持久化 AES-256-GCM 密文与公开元数据，绝不以明文保存或回显凭据。
/// </summary>
public sealed class StorageCredential : TenantScopedEntity
{
    public const string AlgorithmVersion = "AES-256-GCM:v1";
    public const int NonceBase64Length = 16;
    public const int TagBase64Length = 24;
    public const int MaxCiphertextBase64Length = 16384;
    public const int MaxKeyIdLength = 512;

    private StorageCredential()
    {
    }

    private StorageCredential(
        Guid tenantId,
        Guid id,
        Guid storageProfileId,
        int versionNo,
        string keyId,
        string nonce,
        string ciphertext,
        string tag,
        DateTimeOffset createdAt,
        DateTimeOffset activatedAt)
        : base(tenantId)
    {
        Id = id;
        StorageProfileId = storageProfileId;
        VersionNo = versionNo;
        Status = CredentialStatus.Active;
        KeyId = keyId;
        Nonce = nonce;
        Ciphertext = ciphertext;
        Tag = tag;
        CreatedAt = createdAt;
        ActivatedAt = activatedAt;
    }

    public Guid Id { get; private set; }

    public Guid StorageProfileId { get; private set; }

    public int VersionNo { get; private set; }

    public CredentialStatus Status { get; private set; }

    public string KeyId { get; private set; } = string.Empty;

    public string StoredAlgorithmVersion { get; private set; } = AlgorithmVersion;

    public string Nonce { get; private set; } = string.Empty;

    public string Ciphertext { get; private set; } = string.Empty;

    public string Tag { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ActivatedAt { get; private set; }

    public DateTimeOffset? RetiredAt { get; private set; }

    public DateTimeOffset? OverlapUntil { get; private set; }

    public static StorageCredential Create(
        StorageProfile profile,
        Guid id,
        int versionNo,
        string keyId,
        string nonce,
        string ciphertext,
        string tag,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (id == Guid.Empty) throw new ArgumentException("凭据 Id 不能为空。", nameof(id));
        if (versionNo <= 0) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(versionNo);
        if (string.IsNullOrWhiteSpace(keyId) || keyId.Length > MaxKeyIdLength)
            throw new ArgumentException("凭据密钥引用非法。", nameof(keyId));
        if (nonce is null || nonce.Length != NonceBase64Length || !IsBase64Chars(nonce))
            throw new ArgumentException("凭据 Nonce 必须为 12 字节 Base64。", nameof(nonce));
        if (tag is null || tag.Length != TagBase64Length || !IsBase64Chars(tag))
            throw new ArgumentException("凭据 Tag 必须为 16 字节 Base64。", nameof(tag));
        if (string.IsNullOrEmpty(ciphertext) || ciphertext.Length > MaxCiphertextBase64Length || !IsBase64Chars(ciphertext))
            throw new ArgumentException("凭据密文必须为非空 Base64。", nameof(ciphertext));
        var createdAtUtc = createdAt.ToUniversalTime();
        return new StorageCredential(
            profile.TenantId, id, profile.Id, versionNo, keyId, nonce, ciphertext, tag, createdAtUtc, createdAtUtc);
    }

    public bool IsUsableAt(DateTimeOffset now) =>
        Status == CredentialStatus.Active
        || (Status == CredentialStatus.Draining && OverlapUntil.HasValue && OverlapUntil.Value > now.ToUniversalTime());

    public void MarkDraining(DateTimeOffset overlapUntil)
    {
        if (Status != CredentialStatus.Active)
            throw new InvalidOperationException("只有 Active 凭据可以进入 Draining 轮换窗口。");
        var boundary = overlapUntil.ToUniversalTime();
        if (boundary <= (ActivatedAt ?? CreatedAt))
            throw new ArgumentOutOfRangeException(nameof(overlapUntil), "轮换窗口必须晚于激活时间。");
        Status = CredentialStatus.Draining;
        OverlapUntil = boundary;
    }

    public void MarkSuperseded(DateTimeOffset retiredAt)
    {
        if (Status != CredentialStatus.Draining)
            throw new InvalidOperationException("只有 Draining 凭据可以在轮换完成后标记为 Superseded。");
        Status = CredentialStatus.Superseded;
        RetiredAt = retiredAt.ToUniversalTime();
        OverlapUntil = null;
        OverlapUntil = null;
    }

    public void MarkRevoked(DateTimeOffset retiredAt)
    {
        if (Status is not (CredentialStatus.Active or CredentialStatus.Draining))
            throw new InvalidOperationException("只有 Active 或 Draining 凭据可以撤销。");
        Status = CredentialStatus.Revoked;
        RetiredAt = retiredAt.ToUniversalTime();
        OverlapUntil = null;
    }

    public void RestoreActiveFromDraining()
    {
        if (Status != CredentialStatus.Draining)
            throw new InvalidOperationException("只有 Draining 凭据可以回退为 Active。");
        Status = CredentialStatus.Active;
        OverlapUntil = null;
    }

    private static bool IsBase64Chars(string value)
    {
        foreach (var c in value)
        {
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/' or '='))
                return false;
        }

        return true;
    }
}
