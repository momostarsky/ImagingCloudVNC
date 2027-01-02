using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Gateways.Domain;

/// <summary>
/// Gateway 注册 Enrollment Token：数据库仅保存 SHA-256 哈希，明文仅在签发时返回一次；
/// 明文格式为 cvna_enr_v1.&lt;tenantId&gt;.&lt;base64url(32 random bytes)&gt;，租户前缀仅用于在 RLS 下定位候选租户，不构成授权。
/// </summary>
public sealed class EnrollmentToken : TenantScopedEntity
{
    public const string Prefix = "cvna_enr_v1";

    private EnrollmentToken()
    {
    }

    public EnrollmentToken(
        Guid tenantId,
        Guid id,
        Guid gatewayId,
        string tokenHash,
        string purpose,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id 不能为空。", nameof(id));
        if (gatewayId == Guid.Empty) throw new ArgumentException("GatewayId 不能为空。", nameof(gatewayId));
        if (string.IsNullOrWhiteSpace(tokenHash) || tokenHash.Length != 64 || !tokenHash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new ArgumentException("TokenHash 必须为 64 位小写十六进制 SHA-256。", nameof(tokenHash));
        if (string.IsNullOrWhiteSpace(purpose) || purpose.Length > 32)
            throw new ArgumentException("Purpose 必须为 1-32 位非空字符串。", nameof(purpose));
        if (expiresAt <= createdAt)
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "ExpiresAt 必须晚于 CreatedAt。");
        Id = id;
        GatewayId = gatewayId;
        TokenHash = tokenHash;
        Purpose = purpose;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid GatewayId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public string Purpose { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsConsumed => ConsumedAt.HasValue;

    public bool IsRevoked => RevokedAt.HasValue;

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public EnrollmentToken WithConsumedAt(DateTimeOffset now)
    {
        if (ConsumedAt.HasValue || RevokedAt.HasValue)
            throw new InvalidOperationException("令牌已消费或已吊销。");
        var copy = Clone();
        copy.ConsumedAt = now;
        return copy;
    }

    public EnrollmentToken WithRevokedAt(DateTimeOffset now)
    {
        if (ConsumedAt.HasValue)
            throw new InvalidOperationException("已消费令牌不可吊销。");
        var copy = Clone();
        copy.RevokedAt = now;
        return copy;
    }

    private EnrollmentToken Clone()
    {
        var copy = new EnrollmentToken(TenantId, Id, GatewayId, TokenHash, Purpose, CreatedAt, ExpiresAt);
        copy.ConsumedAt = ConsumedAt;
        copy.RevokedAt = RevokedAt;
        return copy;
    }
}

/// <summary>Enrollment Token 明文格式工具：解析租户前缀并计算 SHA-256 哈希；任何错误不泄露原始令牌。</summary>
public static class EnrollmentTokenFormat
{
    public static string CreatePlaintext(Guid tenantId, ReadOnlySpan<byte> randomBytes)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId 不能为空。", nameof(tenantId));
        if (randomBytes.Length < 32) throw new ArgumentException("随机熵不足 32 字节。", nameof(randomBytes));
        var encoded = Convert.ToBase64String(randomBytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{EnrollmentToken.Prefix}.{tenantId:D}.{encoded}";
    }

    public static bool TryParseTenant(string? plaintext, out Guid tenantId)
    {
        tenantId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(plaintext)) return false;
        var parts = plaintext.Split('.');
        if (parts.Length != 3
            || !string.Equals(parts[0], EnrollmentToken.Prefix, StringComparison.Ordinal)
            || !Guid.TryParse(parts[1], out tenantId)
            || tenantId == Guid.Empty
            || string.IsNullOrWhiteSpace(parts[2]))
        {
            tenantId = Guid.Empty;
            return false;
        }

        return true;
    }

    public static string ComputeHash(string plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext)) throw new ArgumentException("令牌不能为空。", nameof(plaintext));
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(plaintext));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
