using System.Net;
using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Gateways.Domain;

/// <summary>
/// Gateway 回调预登记白名单：仅允许 callbackAeTitle/Host/Port/TLS 指纹/并发上限字段；
/// 不保存任何明文密钥、口令或私钥。
/// </summary>
public sealed class GatewayCallbackProfile : TenantScopedEntity
{
    private GatewayCallbackProfile()
    {
    }

    public GatewayCallbackProfile(
        Guid tenantId,
        Guid id,
        Guid gatewayId,
        string callbackAeTitle,
        string host,
        int port,
        string tlsFingerprintSha256,
        int maxConcurrency,
        DateTimeOffset registeredAt) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id 不能为空。", nameof(id));
        if (gatewayId == Guid.Empty) throw new ArgumentException("GatewayId 不能为空。", nameof(gatewayId));
        Id = id;
        GatewayId = gatewayId;
        CallbackAeTitle = AeTitleRules.Normalize(callbackAeTitle);
        Host = ValidateHost(host);
        Port = ValidatePort(port);
        TlsFingerprintSha256 = ValidateFingerprint(tlsFingerprintSha256);
        MaxConcurrency = ValidateConcurrency(maxConcurrency);
        RegisteredAt = registeredAt;
    }

    public Guid Id { get; private set; }

    public Guid GatewayId { get; private set; }

    public string CallbackAeTitle { get; private set; } = string.Empty;

    public string Host { get; private set; } = string.Empty;

    public int Port { get; private set; }

    public string TlsFingerprintSha256 { get; private set; } = string.Empty;

    public int MaxConcurrency { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    public void Update(
        string callbackAeTitle,
        string host,
        int port,
        string tlsFingerprintSha256,
        int maxConcurrency)
    {
        CallbackAeTitle = AeTitleRules.Normalize(callbackAeTitle);
        Host = ValidateHost(host);
        Port = ValidatePort(port);
        TlsFingerprintSha256 = ValidateFingerprint(tlsFingerprintSha256);
        MaxConcurrency = ValidateConcurrency(maxConcurrency);
    }

    public static string ValidateHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host 不能为空。", nameof(host));
        var trimmed = host.Trim();
        if (trimmed.Length > 253)
            throw new ArgumentException("Host 长度非法。", nameof(host));
        if (IPAddress.TryParse(trimmed, out _))
            return trimmed;
        if (Uri.CheckHostName(trimmed) != UriHostNameType.Dns)
            throw new ArgumentException("Host 必须为合法 DNS 主机名或 IP 地址。", nameof(host));
        if (trimmed.Any(char.IsWhiteSpace) || trimmed.Contains("://", StringComparison.Ordinal))
            throw new ArgumentException("Host 不得包含空白或 URL 协议。", nameof(host));
        return trimmed.ToLowerInvariant();
    }

    public static int ValidatePort(int port) =>
        port is >= 1 and <= 65535 ? port : throw new ArgumentOutOfRangeException(nameof(port), "Port 必须在 1-65535 之间。");

    public static string ValidateFingerprint(string? fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint))
            throw new ArgumentException("TlsFingerprintSha256 不能为空。", nameof(fingerprint));
        var normalized = fingerprint.Trim().ToLowerInvariant();
        if (normalized.Length != 64 || !normalized.All(char.IsAsciiHexDigit))
            throw new ArgumentException("TlsFingerprintSha256 必须为 64 位十六进制 SHA-256。", nameof(fingerprint));
        return normalized;
    }

    public static int ValidateConcurrency(int maxConcurrency) =>
        maxConcurrency is >= 1 and <= 1024
            ? maxConcurrency
            : throw new ArgumentOutOfRangeException(nameof(maxConcurrency), "MaxConcurrency 必须在 1-1024 之间。");
}
