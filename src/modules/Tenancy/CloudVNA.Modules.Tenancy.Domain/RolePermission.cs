using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Tenancy.Domain;

/// <summary>角色-权限点映射（租户作用域）；同一角色下权限点编码唯一。</summary>
public sealed class RolePermission : TenantScopedEntity
{
    private RolePermission()
    {
    }

    public RolePermission(Guid tenantId, Guid id, Guid roleId, string permissionCode) : base(tenantId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id 不能为空。", nameof(id));
        }

        if (roleId == Guid.Empty)
        {
            throw new ArgumentException("RoleId 不能为空。", nameof(roleId));
        }

        if (string.IsNullOrWhiteSpace(permissionCode))
        {
            throw new ArgumentException("PermissionCode 不能为空。", nameof(permissionCode));
        }

        if (permissionCode.Length > 128 || !permissionCode.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
        {
            throw new ArgumentException("PermissionCode 格式非法。", nameof(permissionCode));
        }

        Id = id;
        RoleId = roleId;
        PermissionCode = permissionCode;
    }

    public Guid Id { get; private set; }

    public Guid RoleId { get; private set; }

    public string PermissionCode { get; private set; } = string.Empty;
}
