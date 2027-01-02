using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Tenancy.Domain;

/// <summary>租户内角色定义（系统六角色或租户自定义角色）；角色编码在租户内唯一。</summary>
public sealed class Role : TenantScopedEntity
{
    private Role()
    {
    }

    public Role(Guid tenantId, Guid id, string code, string displayName, bool isSystem = false) : base(tenantId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id 不能为空。", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ArgumentException("Code 不能为空。", nameof(code));
        }

        if (code.Length > 64 || !code.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            throw new ArgumentException("Code 必须为 1-64 位 ASCII 字母、数字或下划线。", nameof(code));
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("DisplayName 不能为空。", nameof(displayName));
        }

        Id = id;
        Code = code;
        DisplayName = displayName;
        IsSystem = isSystem;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public bool IsSystem { get; private set; }
}
