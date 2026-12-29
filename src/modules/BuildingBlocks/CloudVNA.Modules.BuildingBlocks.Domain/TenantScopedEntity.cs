namespace CloudVNA.Modules.BuildingBlocks.Domain;

/// <summary>
/// 租户业务实体基类：统一声明公共列 <c>tenant_id</c>，禁止实体自行更改租户归属。
/// </summary>
public abstract class TenantScopedEntity : ITenantScoped
{
    protected TenantScopedEntity()
    {
    }

    protected TenantScopedEntity(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId 不能为空。", nameof(tenantId));
        }

        TenantId = tenantId;
    }

    public Guid TenantId { get; protected set; }
}
