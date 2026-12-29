namespace CloudVNA.Modules.BuildingBlocks.Domain;

/// <summary>
/// 标记归属于单一租户的业务实体；对应数据库公共列 <c>tenant_id</c>。
/// </summary>
public interface ITenantScoped
{
    Guid TenantId { get; }
}
