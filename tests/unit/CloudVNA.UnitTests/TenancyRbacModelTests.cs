using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class TenancyRbacModelTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-4111-8111-111111111111");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T01-S01")]
    public void Role_role_permission_and_membership_models_enforce_tenant_scope_and_uniqueness_inputs()
    {
        var role = new Role(TenantId, Guid.NewGuid(), RoleCodes.Doctor, "Doctor", isSystem: true);
        Assert.True(role is ITenantScoped);
        Assert.Equal(TenantId, role.TenantId);
        Assert.Equal(RoleCodes.Doctor, role.Code);

        var permission = new RolePermission(TenantId, Guid.NewGuid(), role.Id, "study.read");
        Assert.True(permission is ITenantScoped);
        Assert.Equal(role.Id, permission.RoleId);

        Assert.Throws<ArgumentException>(() => new Role(Guid.Empty, Guid.NewGuid(), RoleCodes.Doctor, "Doctor"));
        Assert.Throws<ArgumentException>(() => new Role(TenantId, Guid.NewGuid(), "bad code", "Bad"));
        Assert.Throws<ArgumentException>(() => new Role(TenantId, Guid.NewGuid(), RoleCodes.Doctor, " "));
        Assert.Throws<ArgumentException>(() => new RolePermission(TenantId, Guid.NewGuid(), Guid.Empty, "study.read"));
        Assert.Throws<ArgumentException>(() => new RolePermission(TenantId, Guid.NewGuid(), role.Id, "bad permission!"));

        var membership = new Membership(TenantId, Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(MembershipStatus.Active, membership.Status);
        membership.Disable();
        Assert.Equal(MembershipStatus.Disabled, membership.Status);
        membership.Reactivate();
        Assert.Equal(MembershipStatus.Active, membership.Status);

        Assert.Equal(6, RoleCodes.All.Distinct(StringComparer.Ordinal).Count());
        Assert.True(RoleCodes.IsKnown(RoleCodes.PlatformAdmin));
        Assert.False(RoleCodes.IsKnown("UnknownRole"));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T01-S02")]
    public void Permission_catalog_has_unique_codes_covering_all_domains_and_six_role_mapping()
    {
        var codes = PermissionCatalog.All.Select(item => item.Code).ToList();
        Assert.Equal(codes.Count, codes.Distinct(StringComparer.Ordinal).Count());
        Assert.All(codes, code => Assert.True(PermissionCatalog.Contains(code)));

        foreach (var domain in Enum.GetValues<PermissionDomain>())
        {
            Assert.NotEmpty(PermissionCatalog.CodesInDomain(domain));
        }

        Assert.Equal(6, RolePermissionMatrix.Roles.Count);
        Assert.Equal(RoleCodes.All.OrderBy(x => x, StringComparer.Ordinal), RolePermissionMatrix.Roles.OrderBy(x => x, StringComparer.Ordinal));
        foreach (var role in RoleCodes.All)
        {
            var permissions = RolePermissionMatrix.PermissionsFor(role);
            Assert.NotEmpty(permissions);
            Assert.All(permissions, permission => Assert.True(PermissionCatalog.Contains(permission)));
        }

        Assert.All(codes, code =>
            Assert.Contains(RoleCodes.All, role => RolePermissionMatrix.PermissionsFor(role).Contains(code)));

        Assert.True(PermissionEvaluator.IsAllowed(RoleCodes.Doctor, "study.download"));
        Assert.False(PermissionEvaluator.IsAllowed(RoleCodes.Auditor, "study.download"));
        Assert.False(PermissionEvaluator.IsAllowed(RoleCodes.Auditor, "instance.download"));
        Assert.False(PermissionEvaluator.IsAllowed(RoleCodes.Researcher, "member.manage"));
        Assert.False(PermissionEvaluator.IsAllowed(RoleCodes.Doctor, "platform.operate"));
        Assert.True(PermissionEvaluator.IsAllowed(RoleCodes.HospitalAdmin, "member.manage"));
        Assert.True(PermissionEvaluator.IsAllowed(RoleCodes.PlatformAdmin, "platform.operate"));
        Assert.Throws<ArgumentException>(() => RolePermissionMatrix.PermissionsFor("UnknownRole"));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T01-S03")]
    public void Tenancy_entities_are_tenant_scoped_and_require_non_empty_tenant_id()
    {
        Assert.True(typeof(Role).IsAssignableTo(typeof(ITenantScoped)));
        Assert.True(typeof(RolePermission).IsAssignableTo(typeof(ITenantScoped)));
        Assert.True(typeof(Membership).IsAssignableTo(typeof(ITenantScoped)));
        Assert.True(typeof(RoleAssignment).IsAssignableTo(typeof(ITenantScoped)));

        Assert.Throws<ArgumentException>(() => new Membership(Guid.Empty, Guid.NewGuid(), Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => new RoleAssignment(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), RoleCodes.Doctor));
        Assert.Throws<ArgumentException>(() => new RolePermission(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), "study.read"));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T01-S04")]
    public void Rbac_baseline_matrix_and_anti_tamper_checks_cover_tc_mt_007_008_010()
    {
        // TC-MT-010：六角色逐格允许/禁止。
        var allowed = new (string Role, string Permission)[]
        {
            (RoleCodes.PlatformAdmin, "platform.operate"),
            (RoleCodes.HospitalAdmin, "gateway.manage"),
            (RoleCodes.Doctor, "study.download"),
            (RoleCodes.Technician, "manifest.verify"),
            (RoleCodes.Researcher, "export.create"),
            (RoleCodes.Auditor, "audit.read"),
        };
        Assert.All(allowed, item => Assert.True(PermissionEvaluator.IsAllowed(item.Role, item.Permission)));

        var denied = new (string Role, string Permission)[]
        {
            (RoleCodes.Doctor, "member.manage"),
            (RoleCodes.Technician, "study.download"),
            (RoleCodes.Researcher, "instance.download"),
            (RoleCodes.Auditor, "study.download"),
            (RoleCodes.HospitalAdmin, "platform.operate"),
            (RoleCodes.PlatformAdmin, "instance.download"),
        };
        Assert.All(denied, item => Assert.False(PermissionEvaluator.IsAllowed(item.Role, item.Permission)));

        // TC-MT-007/008：权限仅来自服务端解析的上下文；伪造 tenantId 或跨租户资源不匹配一律拒绝。
        var permissions = RbacAuthorizationService.ResolvePermissions(true, [RoleCodes.Doctor]);
        var context = new UserTenantContext(TenantId, Guid.NewGuid(), Guid.NewGuid(), permissions);
        Assert.True(RbacAuthorizationService.Authorize(context, "study.read", TenantId).Allowed);
        var crossTenant = RbacAuthorizationService.Authorize(context, "study.read", Guid.NewGuid());
        Assert.False(crossTenant.Allowed);
        Assert.Equal("CROSS_TENANT_NOT_FOUND", crossTenant.ReasonCode);
        Assert.False(RbacAuthorizationService.Authorize(context, "member.manage").Allowed);
        Assert.Empty(RbacAuthorizationService.ResolvePermissions(false, [RoleCodes.Doctor]));
        Assert.Empty(RbacAuthorizationService.ResolvePermissions(true, ["ForgedRole"]));
        Assert.Equal(
            RolePermissionMatrix.PermissionsFor(RoleCodes.Doctor).OrderBy(x => x, StringComparer.Ordinal),
            RbacAuthorizationService.ResolvePermissions(true, [RoleCodes.Doctor, "ForgedRole"]).OrderBy(x => x, StringComparer.Ordinal));
    }
}
