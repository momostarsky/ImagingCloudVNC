using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Tenancy.Domain;

public sealed class Membership : TenantScopedEntity
{
    private Membership()
    {
    }

    public Membership(Guid tenantId, Guid id, Guid userId) : base(tenantId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Id 不能为空。", nameof(id));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId 不能为空。", nameof(userId));
        }

        Id = id;
        UserId = userId;
        Status = MembershipStatus.Active;
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public MembershipStatus Status { get; private set; }

    public void Disable()
    {
        Status = MembershipStatus.Disabled;
    }

    public void Reactivate()
    {
        Status = MembershipStatus.Active;
    }
}
