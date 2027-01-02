using CloudVNA.ApiHost.Pages.Admin;
using CloudVNA.Infrastructure.Admin;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class AdminPortalTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid MemberA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid MemberB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly Guid GatewayA = Guid.Parse("cccccccc-1111-4111-8111-111111111111");
    private static readonly Guid GatewayB = Guid.Parse("dddddddd-2222-4222-8222-222222222222");
    private static readonly Guid CertA = Guid.Parse("eeeeeeee-1111-4111-8111-111111111111");
    private static readonly Guid CertB = Guid.Parse("ffffffff-2222-4222-8222-222222222222");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T10-S03")]
    public async Task Admin_pages_are_visible_only_to_authorized_roles_and_cross_tenant_resources_return_not_found()
    {
        var query = new FakeAdminPortalQuery();
        var adminContext = new UserTenantContext(
            TenantA,
            Guid.NewGuid(),
            Guid.NewGuid(),
            RbacAuthorizationService.ResolvePermissions(true, [RoleCodes.HospitalAdmin]));
        var doctorContext = new UserTenantContext(
            TenantA,
            Guid.NewGuid(),
            Guid.NewGuid(),
            RbacAuthorizationService.ResolvePermissions(true, [RoleCodes.Doctor]));

        var adminAccessor = new FakeAccessor(adminContext);
        var members = new MembersModel(query, adminAccessor);
        var result = await members.OnGetAsync();
        Assert.IsType<PageResult>(result);
        Assert.Single(members.Members);
        Assert.Equal(MemberA, members.Members[0].Id);
        Assert.True(members.Capabilities.CanManageMembers);
        Assert.True(members.Capabilities.CanManageGateways);
        Assert.True(members.Capabilities.CanIssueCertificates);
        Assert.True(members.Capabilities.CanRevokeCertificates);

        // 跨租户资源详情返回 404（不泄露存在性）。
        var crossMember = await new MembersModel(query, adminAccessor).OnGetAsync(MemberB);
        Assert.IsType<NotFoundResult>(crossMember);
        var crossGateway = await new GatewaysModel(query, adminAccessor).OnGetAsync(GatewayB);
        Assert.IsType<NotFoundResult>(crossGateway);
        var crossCertificate = await new CertificatesModel(query, adminAccessor).OnGetAsync(CertB);
        Assert.IsType<NotFoundResult>(crossCertificate);

        // 同租户详情正常返回。
        var ownMember = await new MembersModel(query, adminAccessor).OnGetAsync(MemberA);
        Assert.IsType<PageResult>(ownMember);
        var ownGateway = await new GatewaysModel(query, adminAccessor).OnGetAsync(GatewayA);
        Assert.IsType<PageResult>(ownGateway);
        var ownCertificate = await new CertificatesModel(query, adminAccessor).OnGetAsync(CertA);
        Assert.IsType<PageResult>(ownCertificate);

        // Doctor 无管理读权限：页面不可见（403），操作按钮能力全为 false，服务端 POST 独立拒绝。
        var doctorAccessor = new FakeAccessor(doctorContext);
        var forbiddenMembers = await new MembersModel(query, doctorAccessor).OnGetAsync();
        Assert.IsType<ForbidResult>(forbiddenMembers);
        var forbiddenGateways = await new GatewaysModel(query, doctorAccessor).OnGetAsync();
        Assert.IsType<ForbidResult>(forbiddenGateways);
        var forbiddenCertificates = await new CertificatesModel(query, doctorAccessor).OnGetAsync();
        Assert.IsType<ForbidResult>(forbiddenCertificates);
        Assert.IsType<ForbidResult>(new MembersModel(query, doctorAccessor).OnPostDisableAsync(MemberA));
        Assert.IsType<ForbidResult>(new GatewaysModel(query, doctorAccessor).OnPostPauseAsync(GatewayA));
        Assert.IsType<ForbidResult>(new CertificatesModel(query, doctorAccessor).OnPostRevokeAsync(CertA));

        // 未认证上下文拒绝访问。
        var anonymous = new FakeAccessor(null);
        Assert.IsType<ForbidResult>(await new MembersModel(query, anonymous).OnGetAsync());

        // 页面源码包含基于能力的按钮隐藏与跨租户 404 处理。
        var repoRoot = FindRepoRoot();
        foreach (var page in new[] { "Members.cshtml", "Gateways.cshtml", "Certificates.cshtml" })
        {
            var content = File.ReadAllText(Path.Combine(repoRoot, "src/hosts/CloudVNA.ApiHost/Pages/Admin", page));
            Assert.Contains("Model.Capabilities.", content, StringComparison.Ordinal);
        }
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CloudVNA.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("无法定位仓库根目录。");
    }

    private sealed class FakeAccessor(ITenantContext? current) : ITenantContextAccessor
    {
        public ITenantContext? Current { get; set; } = current;

        public ITenantContext RequireCurrent() => Current ?? throw new InvalidOperationException("无当前上下文。");

        public IDisposable Push(ITenantContext context)
        {
            var previous = Current;
            Current = context;
            return new Scope(() => Current = previous);
        }

        private sealed class Scope(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }

    private sealed class FakeAdminPortalQuery : IAdminPortalQuery
    {
        private static readonly AdminMemberView MemberView = new(MemberA, Guid.NewGuid(), "Active", [RoleCodes.HospitalAdmin]);
        private static readonly AdminGatewayView GatewayView = new(GatewayA, "gateway-a", "Active", new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero));
        private static readonly AdminCertificateView CertificateView = new(
            CertA, GatewayA, "Active", new string('a', 64),
            new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 4, 1, 0, 0, 0, TimeSpan.Zero),
            null);

        public Task<IReadOnlyList<AdminMemberView>> ListMembersAsync(ITenantContext context, CancellationToken cancellationToken = default)
        {
            Require(context, AdminPortalService.MemberReadPermission);
            return Task.FromResult<IReadOnlyList<AdminMemberView>>(context.TenantId == TenantA ? [MemberView] : []);
        }

        public Task<AdminMemberView?> FindMemberAsync(ITenantContext context, Guid memberId, CancellationToken cancellationToken = default)
        {
            Require(context, AdminPortalService.MemberReadPermission);
            return Task.FromResult(context.TenantId == TenantA && memberId == MemberA ? MemberView : null);
        }

        public Task<IReadOnlyList<AdminGatewayView>> ListGatewaysAsync(ITenantContext context, CancellationToken cancellationToken = default)
        {
            Require(context, AdminPortalService.GatewayReadPermission);
            return Task.FromResult<IReadOnlyList<AdminGatewayView>>(context.TenantId == TenantA ? [GatewayView] : []);
        }

        public Task<AdminGatewayView?> FindGatewayAsync(ITenantContext context, Guid gatewayId, CancellationToken cancellationToken = default)
        {
            Require(context, AdminPortalService.GatewayReadPermission);
            return Task.FromResult(context.TenantId == TenantA && gatewayId == GatewayA ? GatewayView : null);
        }

        public Task<IReadOnlyList<AdminCertificateView>> ListCertificatesAsync(ITenantContext context, CancellationToken cancellationToken = default)
        {
            Require(context, AdminPortalService.CertificateReadPermission);
            return Task.FromResult<IReadOnlyList<AdminCertificateView>>(context.TenantId == TenantA ? [CertificateView] : []);
        }

        public Task<AdminCertificateView?> FindCertificateAsync(ITenantContext context, Guid certificateId, CancellationToken cancellationToken = default)
        {
            Require(context, AdminPortalService.CertificateReadPermission);
            return Task.FromResult(context.TenantId == TenantA && certificateId == CertA ? CertificateView : null);
        }

        public AdminPortalCapabilities GetCapabilities(ITenantContext context) =>
            new(
                RbacAuthorizationService.Authorize(context, "member.manage").Allowed,
                RbacAuthorizationService.Authorize(context, "gateway.manage").Allowed,
                RbacAuthorizationService.Authorize(context, "certificate.issue").Allowed,
                RbacAuthorizationService.Authorize(context, "certificate.revoke").Allowed);

        private static void Require(ITenantContext context, string permission)
        {
            if (!RbacAuthorizationService.Authorize(context, permission).Allowed)
            {
                throw new AdminPortalAuthorizationException(permission);
            }
        }
    }
}
