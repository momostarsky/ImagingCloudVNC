using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Authentication;
using System.Security.Cryptography;

namespace CloudVNA.Modules.Ingestion.Application.Security;

public enum GatewayCertificateStatus
{
    PendingActivation,
    Active,
    Revoked,
    Expired,
    Superseded,
}

/// <summary>Ingestion mTLS 所需的最小 Gateway 证书绑定视图；仅含指纹，不提供 Issuer/Serial 回退字段。</summary>
public sealed record GatewayCertificateBinding(
    Guid TenantId,
    Guid GatewayId,
    Guid CredentialId,
    string DerSha256,
    GatewayCertificateStatus Status,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    DateTimeOffset? OverlapUntil = null,
    DateTimeOffset? RevokedAt = null);

public interface IGatewayCertificateDirectory
{
    Task<GatewayCertificateBinding?> FindByFingerprintAsync(string derSha256, CancellationToken cancellationToken = default);
}

/// <summary>按 DER SHA-256 精确匹配的目录；键为 64 位小写十六进制指纹，不存在任何其他匹配键。</summary>
public sealed class InMemoryGatewayCertificateDirectory : IGatewayCertificateDirectory
{
    private readonly ConcurrentDictionary<string, GatewayCertificateBinding> _bindings = new(StringComparer.Ordinal);

    public void Register(GatewayCertificateBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (!GatewayMtlsAuthenticator.IsValidFingerprint(binding.DerSha256))
            throw new ArgumentException("DerSha256 必须为 64 位小写十六进制 SHA-256 指纹。", nameof(binding));
        _bindings[binding.DerSha256] = binding;
    }

    public void Remove(Guid credentialId)
    {
        foreach (var pair in _bindings)
        {
            if (pair.Value.CredentialId == credentialId)
            {
                _bindings.TryRemove(pair.Key, out _);
            }
        }
    }

    public Task<GatewayCertificateBinding?> FindByFingerprintAsync(string derSha256, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!GatewayMtlsAuthenticator.IsValidFingerprint(derSha256))
        {
            return Task.FromResult<GatewayCertificateBinding?>(null);
        }

        return Task.FromResult(_bindings.TryGetValue(derSha256, out var binding) ? binding : null);
    }
}

public sealed record GatewaySecurityError(int StatusCode, string Code, string Title, string Detail);

public sealed record GatewayAuthenticationResult(
    bool Allowed,
    Guid TenantId,
    Guid GatewayId,
    Guid CredentialId,
    string DerSha256,
    GatewaySecurityError? Error)
{
    public static GatewayAuthenticationResult Allow(GatewayCertificateBinding binding) =>
        new(true, binding.TenantId, binding.GatewayId, binding.CredentialId, binding.DerSha256, null);

    public static GatewayAuthenticationResult Deny(int statusCode, string code, string title, string detail) =>
        new(false, Guid.Empty, Guid.Empty, Guid.Empty, string.Empty, new GatewaySecurityError(statusCode, code, title, detail));
}

/// <summary>
/// Gateway 客户端证书认证：仅根据客户端证书原始 DER 的 SHA-256 指纹做精确匹配；
/// 严禁仅凭 Issuer+Serial 放行，也不存在“指纹匹配或 Issuer+Serial 匹配”的或逻辑。
/// 错误响应仅返回稳定错误码与通用描述，不泄漏内部路径、SQL、指纹或异常细节。
/// </summary>
public sealed class GatewayMtlsAuthenticator
{
    private readonly IGatewayCertificateDirectory _directory;
    private readonly TimeProvider _timeProvider;

    public GatewayMtlsAuthenticator(IGatewayCertificateDirectory directory, TimeProvider? timeProvider = null)
    {
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<GatewayAuthenticationResult> AuthenticateAsync(byte[]? clientCertificateDer, CancellationToken cancellationToken = default)
    {
        if (clientCertificateDer is null || clientCertificateDer.Length == 0)
        {
            return GatewayAuthenticationResult.Deny(401, "MTLS_CERT_REQUIRED", "客户端证书缺失", "需要提供已登记的 Gateway 客户端证书。");
        }

        var fingerprint = ComputeFingerprint(clientCertificateDer);
        var binding = await _directory.FindByFingerprintAsync(fingerprint, cancellationToken).ConfigureAwait(false);
        if (binding is null)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_UNKNOWN_FINGERPRINT", "客户端证书未登记", "客户端证书指纹未匹配到已登记的 Gateway 凭证。");
        }

        if (!string.Equals(binding.DerSha256, fingerprint, StringComparison.Ordinal))
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_UNKNOWN_FINGERPRINT", "客户端证书未登记", "客户端证书指纹未匹配到已登记的 Gateway 凭证。");
        }

        var now = _timeProvider.GetUtcNow();
        if (binding.Status == GatewayCertificateStatus.Revoked)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_CERT_REVOKED", "客户端证书已吊销", "该客户端证书已被吊销，禁止建立连接。");
        }

        if (binding.Status == GatewayCertificateStatus.PendingActivation)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_CERT_NOT_ACTIVE", "客户端证书未激活", "该客户端证书尚未完成激活。");
        }

        if (binding.Status == GatewayCertificateStatus.Superseded)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_CERT_SUPERSEDED", "客户端证书已替代", "该客户端证书已被替代。");
        }

        if (now < binding.NotBefore)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_CERT_NOT_YET_VALID", "客户端证书尚未生效", "该客户端证书尚未到生效时间。");
        }

        if (binding.Status == GatewayCertificateStatus.Expired || now >= binding.NotAfter)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_CERT_EXPIRED", "客户端证书已过期", "该客户端证书已超过有效期。");
        }

        if (binding.OverlapUntil.HasValue && now >= binding.OverlapUntil.Value)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_CERT_EXPIRED", "客户端证书已过期", "该客户端证书已超过有效期。");
        }

        if (binding.Status != GatewayCertificateStatus.Active || binding.TenantId == Guid.Empty || binding.GatewayId == Guid.Empty)
        {
            return GatewayAuthenticationResult.Deny(403, "MTLS_CERT_NOT_USABLE", "客户端证书不可用", "该客户端证书当前不可用于接入。");
        }

        return GatewayAuthenticationResult.Allow(binding);
    }

    public static string ComputeFingerprint(byte[] certificateDer)
    {
        ArgumentNullException.ThrowIfNull(certificateDer);
        return Convert.ToHexString(SHA256.HashData(certificateDer)).ToLowerInvariant();
    }

    public static bool IsValidFingerprint(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

public sealed record GatewayRateLimitOptions(int TenantLimit, int GatewayLimit, TimeSpan Window)
{
    public static GatewayRateLimitOptions Default { get; } = new(600, 120, TimeSpan.FromMinutes(1));

    public void Validate()
    {
        if (TenantLimit <= 0) throw new ArgumentOutOfRangeException(nameof(TenantLimit), "租户限流阈值必须大于 0。");
        if (GatewayLimit <= 0) throw new ArgumentOutOfRangeException(nameof(GatewayLimit), "Gateway 限流阈值必须大于 0。");
        if (Window <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(Window), "限流窗口必须大于 0。");
    }
}

public sealed record RateLimitDecision(bool Allowed, string Scope, int Limit, int Remaining, TimeSpan RetryAfter)
{
    public static RateLimitDecision Permit(string scope, int limit, int remaining) =>
        new(true, scope, limit, remaining, TimeSpan.Zero);

    public static RateLimitDecision Reject(string scope, int limit, TimeSpan retryAfter) =>
        new(false, scope, limit, 0, retryAfter);
}

/// <summary>按租户与 Gateway 两级固定窗口限流；线程安全，使用可控时钟便于确定性测试。</summary>
public sealed class GatewayRateLimiter
{
    private readonly GatewayRateLimitOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<Guid, WindowCounter> _tenantCounters = [];
    private readonly Dictionary<(Guid TenantId, Guid GatewayId), WindowCounter> _gatewayCounters = [];
    private readonly object _gate = new();

    public GatewayRateLimiter(GatewayRateLimitOptions options, TimeProvider? timeProvider = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _options.Validate();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public GatewayRateLimitOptions Options => _options;

    public RateLimitDecision TryAcquire(Guid tenantId, Guid gatewayId)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId 不能为空。", nameof(tenantId));
        if (gatewayId == Guid.Empty) throw new ArgumentException("GatewayId 不能为空。", nameof(gatewayId));

        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            var tenant = GetOrReset(_tenantCounters, tenantId, now);
            if (tenant.Count >= _options.TenantLimit)
            {
                return RateLimitDecision.Reject("tenant", _options.TenantLimit, RetryAfter(tenant.WindowEnd, now));
            }

            var gatewayKey = (tenantId, gatewayId);
            var gateway = GetOrReset(_gatewayCounters, gatewayKey, now);
            if (gateway.Count >= _options.GatewayLimit)
            {
                return RateLimitDecision.Reject("gateway", _options.GatewayLimit, RetryAfter(gateway.WindowEnd, now));
            }

            tenant.Count++;
            gateway.Count++;
            var remaining = Math.Min(_options.TenantLimit - tenant.Count, _options.GatewayLimit - gateway.Count);
            return RateLimitDecision.Permit("tenant", _options.TenantLimit, remaining);
        }
    }

    private WindowCounter GetOrReset<TKey>(Dictionary<TKey, WindowCounter> counters, TKey key, DateTimeOffset now)
        where TKey : notnull
    {
        if (!counters.TryGetValue(key, out var counter) || counter.WindowEnd <= now)
        {
            counter = new WindowCounter(0, now + _options.Window);
            counters[key] = counter;
        }

        return counter;
    }

    private static TimeSpan RetryAfter(DateTimeOffset windowEnd, DateTimeOffset now)
    {
        var remaining = windowEnd - now;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private sealed class WindowCounter(int count, DateTimeOffset windowEnd)
    {
        public int Count { get; set; } = count;

        public DateTimeOffset WindowEnd { get; } = windowEnd;
    }
}

public sealed record TlsPolicyDecision(bool Allowed, string? Code, string? Title, string? Detail)
{
    public static TlsPolicyDecision Allow() => new(true, null, null, null);

    public static TlsPolicyDecision Deny(string code, string title, string detail) => new(false, code, title, detail);
}

/// <summary>TLS 安全基线：仅允许 TLS 1.2（ECDHE 前向保密）与 TLS 1.3，禁用弱套件与匿名/无加密算法。</summary>
public static class TlsSecurityPolicy
{
    public const SslProtocols AllowedProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;

    private static readonly string[] WeakCipherMarkers = ["Null", "Anon", "Rc4", "TripleDes", "Des", "None", "Export"];

    public static bool IsAllowedProtocol(SslProtocols protocol) =>
        protocol is SslProtocols.Tls12 or SslProtocols.Tls13;

    public static TlsPolicyDecision Evaluate(string? protocol, string? cipher, string? keyExchange)
    {
        if (string.IsNullOrWhiteSpace(protocol)
            || !(string.Equals(protocol, "Tls12", StringComparison.OrdinalIgnoreCase)
                || string.Equals(protocol, "Tls13", StringComparison.OrdinalIgnoreCase)))
        {
            return TlsPolicyDecision.Deny("TLS_VERSION_REJECTED", "TLS 版本不符合安全基线", "仅允许使用 TLS 1.2 或 TLS 1.3。");
        }

        if (string.IsNullOrWhiteSpace(cipher)
            || WeakCipherMarkers.Any(marker => cipher.Contains(marker, StringComparison.OrdinalIgnoreCase)))
        {
            return TlsPolicyDecision.Deny("TLS_CIPHER_REJECTED", "TLS 密码套件不符合安全基线", "当前连接使用的密码套件不在允许范围内。");
        }

        if (string.Equals(protocol, "Tls12", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(keyExchange)
                || !(keyExchange.Contains("Ecdhe", StringComparison.OrdinalIgnoreCase)
                    || keyExchange.Contains("Dhe", StringComparison.OrdinalIgnoreCase)))
            {
                return TlsPolicyDecision.Deny("TLS_KEY_EXCHANGE_REJECTED", "TLS 密钥交换不符合安全基线", "TLS 1.2 仅允许使用 ECDHE 前向保密密钥交换。");
            }
        }

        return TlsPolicyDecision.Allow();
    }
}

public sealed record IngestionProblemPayload(
    string Type,
    string Title,
    int Status,
    string Detail,
    string Code,
    string TraceId);

public static class IngestionProblemFactory
{
    public static IngestionProblemPayload Create(GatewaySecurityError error, string traceId) =>
        new(
            $"urn:cloudvna:problem:{error.Code.ToLowerInvariant()}",
            error.Title,
            error.StatusCode,
            error.Detail,
            error.Code,
            string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) : traceId);

    public static IngestionProblemPayload RateLimited(RateLimitDecision decision, string traceId)
    {
        var detail = string.Equals(decision.Scope, "gateway", StringComparison.Ordinal)
            ? "该 Gateway 的请求频率超过限制，请稍后重试。"
            : "该租户的请求频率超过限制，请稍后重试。";
        return new IngestionProblemPayload(
            "urn:cloudvna:problem:rate-limit-exceeded",
            "请求频率超过限制",
            429,
            detail,
            "RATE_LIMIT_EXCEEDED",
            string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) : traceId);
    }

    public static IngestionProblemPayload TlsRejected(TlsPolicyDecision decision, string traceId) =>
        new(
            $"urn:cloudvna:problem:{(decision.Code ?? "tls-rejected").ToLowerInvariant()}",
            decision.Title ?? "TLS 不符合安全基线",
            403,
            decision.Detail ?? "当前连接不符合 TLS 安全基线。",
            decision.Code ?? "TLS_REJECTED",
            string.IsNullOrWhiteSpace(traceId) ? Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) : traceId);
}
