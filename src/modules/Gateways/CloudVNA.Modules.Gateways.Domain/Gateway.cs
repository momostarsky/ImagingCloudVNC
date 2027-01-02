using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Gateways.Domain;

public enum GatewayStatus
{
    Active,
    Suspended,
}

/// <summary>租户内 Gateway 注册记录；状态仅允许 Active ↔ Suspended，暂停后不得接受机器认证。</summary>
public sealed class Gateway : TenantScopedEntity
{
    private Gateway()
    {
    }

    public Gateway(Guid tenantId, Guid id, string name, DateTimeOffset registeredAt) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id 不能为空。", nameof(id));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name 不能为空。", nameof(name));
        if (name.Length > 128) throw new ArgumentException("Name 长度不得超过 128。", nameof(name));
        Id = id;
        Name = name.Trim();
        Status = GatewayStatus.Active;
        RegisteredAt = registeredAt;
        UpdatedAt = registeredAt;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public GatewayStatus Status { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public void Suspend(DateTimeOffset now)
    {
        if (Status == GatewayStatus.Suspended)
            throw new InvalidOperationException("Gateway 已处于暂停状态。");
        Status = GatewayStatus.Suspended;
        UpdatedAt = now;
    }

    public void Resume(DateTimeOffset now)
    {
        if (Status != GatewayStatus.Suspended)
            throw new InvalidOperationException("只有暂停状态的 Gateway 可以恢复。");
        Status = GatewayStatus.Active;
        UpdatedAt = now;
    }
}
