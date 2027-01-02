using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Gateways.Domain;

/// <summary>Gateway 与 Calling AE Title 的绑定；同一租户内 AE Title 唯一，跨租户由 RLS 隔离。</summary>
public sealed class CallingAeBinding : TenantScopedEntity
{
    private CallingAeBinding()
    {
    }

    public CallingAeBinding(Guid tenantId, Guid id, Guid gatewayId, string callingAeTitle, DateTimeOffset boundAt)
        : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id 不能为空。", nameof(id));
        if (gatewayId == Guid.Empty) throw new ArgumentException("GatewayId 不能为空。", nameof(gatewayId));
        Id = id;
        GatewayId = gatewayId;
        CallingAeTitle = AeTitleRules.Normalize(callingAeTitle);
        BoundAt = boundAt;
    }

    public Guid Id { get; private set; }

    public Guid GatewayId { get; private set; }

    public string CallingAeTitle { get; private set; } = string.Empty;

    public DateTimeOffset BoundAt { get; private set; }
}

/// <summary>DICOM AE Title 规范化与校验：1-16 位 ASCII 字母/数字/空格/下划线/连字符，去首尾空白并大写。</summary>
public static class AeTitleRules
{
    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("AE Title 不能为空。", nameof(value));
        var normalized = value.Trim().ToUpperInvariant();
        if (normalized.Length is < 1 or > 16
            || !normalized.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or ' '))
        {
            throw new ArgumentException("AE Title 必须为 1-16 位 ASCII 字母、数字、空格、下划线或连字符。", nameof(value));
        }

        return normalized;
    }
}
