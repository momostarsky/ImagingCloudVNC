using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Tenancy.Domain;

public sealed class RoleAssignment : TenantScopedEntity
{
    private RoleAssignment()
    {
    }

    public RoleAssignment(Guid tenantId, Guid id, Guid membershipId, string roleCode) : base(tenantId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id 不能为空。", nameof(id));
        }

        if (membershipId == Guid.Empty)
        {
            throw new ArgumentException("MembershipId 不能为空。", nameof(membershipId));
        }

        if (string.IsNullOrWhiteSpace(roleCode))
        {
            throw new ArgumentException("RoleCode 不能为空。", nameof(roleCode));
        }

        Id = id;
        MembershipId = membershipId;
        RoleCode = roleCode;
    }

    public Guid Id { get; private set; }

    public Guid MembershipId { get; private set; }

    public string RoleCode { get; private set; } = string.Empty;
}
