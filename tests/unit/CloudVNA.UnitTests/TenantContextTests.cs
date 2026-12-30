using CloudVNA.Modules.BuildingBlocks.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class TenantContextTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid MembershipId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public void Require_throws_fail_closed_when_context_is_missing()
    {
        var exception = Assert.Throws<TenantContextMissingException>(() => TenantContextGuard.Require(null));

        Assert.Contains("fail-closed", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Platform_context_rejects_self_approval()
    {
        Assert.Throws<ArgumentException>(() => new PlatformTenantContext(
            TenantId,
            UserId,
            "ticket-001",
            "maintenance",
            ["platform.read"],
            approverUserId: UserId));
    }

    [Fact]
    public void User_context_freezes_permissions_and_exposes_principal_type()
    {
        var permissions = new List<string> { "imaging.write" };
        var context = new UserTenantContext(TenantId, UserId, MembershipId, permissions);

        permissions.Add("imaging.delete");

        Assert.Equal(TenantContextKind.User, context.Kind);
        Assert.Equal(TenantPrincipalTypes.User, context.PrincipalType);
        Assert.Equal(["imaging.write"], context.Permissions.OrderBy(x => x, StringComparer.Ordinal));
        Assert.DoesNotContain("imaging.delete", context.Permissions);
    }
}
