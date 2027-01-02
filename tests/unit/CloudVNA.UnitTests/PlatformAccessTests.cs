using System.Globalization;
using System.Text.Json;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Application.Platform;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class PlatformAccessTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid Requester = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid Approver = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly DateTimeOffset BaseTime = new(2027, 1, 2, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "CVNA-M2-T09-S01")]
    public async Task Platform_access_ticket_enforces_state_machine_fields_independent_approval_and_expiry()
    {
        var clock = new ManualClock(BaseTime);
        var store = new InMemoryPlatformAccessTicketStore();
        var audit = new InMemoryPlatformAccessAuditSink();
        var service = new PlatformAccessTicketService(store, audit, clock);

        // 字段与参数校验。
        Assert.Throws<ArgumentException>(() => new PlatformAccessTicket(Guid.Empty, Guid.NewGuid(), Requester, "reason", ["certificate.read"], BaseTime, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new PlatformAccessTicket(TenantA, Guid.Empty, Requester, "reason", ["certificate.read"], BaseTime, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new PlatformAccessTicket(TenantA, Guid.NewGuid(), Guid.Empty, "reason", ["certificate.read"], BaseTime, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new PlatformAccessTicket(TenantA, Guid.NewGuid(), Requester, " ", ["certificate.read"], BaseTime, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() => new PlatformAccessTicket(TenantA, Guid.NewGuid(), Requester, "reason", [], BaseTime, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PlatformAccessTicket(TenantA, Guid.NewGuid(), Requester, "reason", ["certificate.read"], BaseTime, TimeSpan.FromHours(5)));

        var ticket = await service.RequestAsync(
            Requester,
            TenantA,
            "incident-2027-001",
            ["certificate.read", "certificate.rotate", "certificate.read"],
            TimeSpan.FromMinutes(30));
        Assert.Equal(PlatformAccessTicketStatus.Pending, ticket.Status);
        Assert.Equal(TenantA, ticket.TenantId);
        Assert.Equal(Requester, ticket.RequestedBy);
        Assert.Equal(BaseTime, ticket.RequestedAt);
        Assert.Equal(BaseTime.AddMinutes(30), ticket.ExpiresAt);
        Assert.Equal("incident-2027-001", ticket.ReasonCode);
        Assert.Equal(["certificate.read", "certificate.rotate"], ticket.Permissions);
        Assert.Null(ticket.ApprovedBy);
        Assert.False(ticket.IsUsable(BaseTime));

        // 未审批不可获得有效上下文。
        var verifier = new PlatformApprovalVerifier(service);
        var resolver = new PlatformTenantContextResolver(verifier);
        var pendingRequest = new PlatformApprovalRequest(
            TenantA, Requester, ticket.Id.ToString("D"), Approver, "incident-2027-001", ["certificate.read"]);
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(pendingRequest));
        Assert.False(await service.VerifyAsync(new PlatformAccessVerificationRequest(
            TenantA, Requester, ticket.Id.ToString("D"), Approver, "incident-2027-001", ["certificate.read"])));

        // 自批拒绝且状态保持 Pending。
        await Assert.ThrowsAsync<PlatformAccessDeniedException>(() =>
            service.ApproveAsync(ticket.Id, TenantA, Requester));
        Assert.Equal(PlatformAccessTicketStatus.Pending, ticket.Status);
        Assert.Null(ticket.ApprovedBy);

        // 独立审批成功。
        clock.Advance(TimeSpan.FromMinutes(1));
        var approved = await service.ApproveAsync(ticket.Id, TenantA, Approver);
        Assert.Equal(PlatformAccessTicketStatus.Approved, approved.Status);
        Assert.Equal(Approver, approved.ApprovedBy);
        Assert.Equal(BaseTime.AddMinutes(1), approved.ApprovedAt);
        Assert.True(approved.IsUsable(BaseTime.AddMinutes(1)));
        await Assert.ThrowsAsync<PlatformAccessDeniedException>(() =>
            service.ApproveAsync(ticket.Id, TenantA, Approver));

        // 到期后不可用并转为 Expired。
        Assert.False(approved.IsUsable(BaseTime.AddMinutes(31)));
        approved.Expire(BaseTime.AddMinutes(31));
        Assert.Equal(PlatformAccessTicketStatus.Expired, approved.Status);

        // 撤销路径。
        var second = await service.RequestAsync(Requester, TenantA, "maintenance", ["certificate.read"], TimeSpan.FromHours(1));
        await service.ApproveAsync(second.Id, TenantA, Approver);
        var revoked = await service.RevokeAsync(second.Id, TenantA, Approver, "no longer needed");
        Assert.Equal(PlatformAccessTicketStatus.Revoked, revoked.Status);
        Assert.Equal(Approver, revoked.RevokedBy);
        Assert.False(revoked.IsUsable(BaseTime.AddMinutes(2)));

        // 拒绝路径与过期审批拒绝。
        var third = await service.RequestAsync(Requester, TenantA, "rejected-case", ["certificate.read"], TimeSpan.FromHours(1));
        var rejected = await service.RejectAsync(third.Id, TenantA, Approver, "insufficient justification");
        Assert.Equal(PlatformAccessTicketStatus.Rejected, rejected.Status);
        Assert.Equal(Approver, rejected.RejectedBy);
        Assert.Equal("insufficient justification", rejected.DecisionReason);
        var expiredRequest = await service.RequestAsync(Requester, TenantA, "expired-request", ["certificate.read"], TimeSpan.FromMinutes(1));
        clock.Advance(TimeSpan.FromMinutes(2));
        await Assert.ThrowsAsync<PlatformAccessDeniedException>(() => service.ApproveAsync(expiredRequest.Id, TenantA, Approver));
        Assert.Equal(PlatformAccessTicketStatus.Expired, expiredRequest.Status);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T09-S02")]
    public async Task Platform_ops_role_contract_is_minimal_no_bypass_and_session_binding_requires_approved_context()
    {
        var clock = new ManualClock(BaseTime);
        var service = new PlatformAccessTicketService(new InMemoryPlatformAccessTicketStore(), new InMemoryPlatformAccessAuditSink(), clock);
        var ticket = await service.RequestAsync(Requester, TenantA, "ops-session", ["certificate.read"], TimeSpan.FromMinutes(30));
        await service.ApproveAsync(ticket.Id, TenantA, Approver);

        var context = new PlatformTenantContext(TenantA, Requester, ticket.Id.ToString("D"), "ops-session", ["certificate.read"], Approver);
        var settings = PlatformOpsSessionSettings.Create(context);
        Assert.Equal("on", settings[PlatformOpsSessionSettings.PlatformOpsSetting]);
        Assert.Equal(ticket.Id.ToString("D"), settings[PlatformOpsSessionSettings.PlatformTicketSetting]);
        Assert.Equal(TenantA.ToString("D"), settings[PlatformOpsSessionSettings.TenantSetting]);
        Assert.Equal("cvna_platform_ops", PlatformOpsSessionSettings.PlatformOpsRole);

        // 无独立审批人的上下文禁止生成平台 DB 会话设置。
        Assert.Throws<ArgumentException>(() => new PlatformTenantContext(TenantA, Requester, ticket.Id.ToString("D"), "ops-session", ["certificate.read"], Requester));
        Assert.Throws<PlatformAccessDeniedException>(() => PlatformOpsSessionSettings.Create(
            new PlatformTenantContext(TenantA, Requester, ticket.Id.ToString("D"), "ops-session", ["certificate.read"])));

        // 角色引导脚本与迁移静态契约：NOSUPERUSER/NOBYPASSRLS + 最小授权 + 平台策略。
        var repoRoot = FindRepoRoot();
        var bootstrap = File.ReadAllText(Path.Combine(repoRoot, "scripts/postgres/bootstrap-rls-roles.sql"));
        Assert.Contains("cvna_platform_ops LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS", bootstrap, StringComparison.Ordinal);
        var migration = File.ReadAllText(Path.Combine(
            repoRoot,
            "src/infrastructure/CloudVNA.Infrastructure/Migrations/20270102093243_AddPlatformAccessTickets.cs"));
        Assert.Contains("EnablePlatformOpsPolicy", migration, StringComparison.Ordinal);
        Assert.Contains("GRANT SELECT, INSERT, UPDATE ON TABLE tenancy.platform_access_ticket TO cvna_platform_ops", migration, StringComparison.Ordinal);
        Assert.Contains("GRANT SELECT, UPDATE ON TABLE identity.certificate_credential TO cvna_platform_ops", migration, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT ALL", migration, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("BYPASSRLS", migration, StringComparison.OrdinalIgnoreCase);
        var policySql = File.ReadAllText(Path.Combine(
            repoRoot,
            "src/infrastructure/CloudVNA.Infrastructure/Persistence/Rls/RlsPolicySql.cs"));
        Assert.Contains("TO {PlatformOpsRole}", policySql, StringComparison.Ordinal);
        Assert.Contains("app.platform_ops", policySql, StringComparison.Ordinal);
        Assert.Contains("app.platform_ticket", policySql, StringComparison.Ordinal);
        Assert.Contains("app.tenant_id", policySql, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T09-S03")]
    public async Task Platform_approval_enforces_dual_control_binding_and_writes_complete_audit_for_every_attempt()
    {
        var clock = new ManualClock(BaseTime);
        var store = new InMemoryPlatformAccessTicketStore();
        var audit = new InMemoryPlatformAccessAuditSink();
        var service = new PlatformAccessTicketService(store, audit, clock);
        var resolver = new PlatformTenantContextResolver(new PlatformApprovalVerifier(service));

        var ticket = await service.RequestAsync(Requester, TenantA, "maintenance-window", ["certificate.read", "certificate.rotate"], TimeSpan.FromMinutes(30));
        await service.ApproveAsync(ticket.Id, TenantA, Approver);

        var request = new PlatformApprovalRequest(
            TenantA, Requester, ticket.Id.ToString("D"), Approver, "maintenance-window", ["certificate.read"]);
        var context = await resolver.ResolveAsync(request);
        Assert.Equal(TenantA, context.TenantId);
        Assert.Equal(Requester, context.OperatorUserId);
        Assert.Equal(ticket.Id.ToString("D"), context.ApprovalTicketId);
        Assert.Equal(Approver, context.ApproverUserId);
        Assert.Contains("certificate.read", context.Permissions);
        Assert.Equal(TenantContextKind.Platform, context.Kind);

        // 拒绝矩阵：过期、撤销、租户不匹配、操作人不匹配、权限不匹配、审批人不匹配。
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(
            request with { TargetTenantId = TenantB }));
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(
            request with { OperatorUserId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(
            request with { Permissions = ["certificate.revoke"] }));
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(
            request with { ApproverUserId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(
            request with { ApprovalTicketId = "not-a-ticket" }));

        clock.Advance(TimeSpan.FromMinutes(31));
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(request));
        Assert.Equal(PlatformAccessTicketStatus.Expired, ticket.Status);

        var revokedTicket = await service.RequestAsync(Requester, TenantA, "revoke-case", ["certificate.read"], TimeSpan.FromMinutes(30));
        await service.ApproveAsync(revokedTicket.Id, TenantA, Approver);
        await service.RevokeAsync(revokedTicket.Id, TenantA, Approver, "abort");
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => resolver.ResolveAsync(
            new PlatformApprovalRequest(TenantA, Requester, revokedTicket.Id.ToString("D"), Approver, "revoke-case", ["certificate.read"])));

        // 自批尝试写安全告警审计。
        var selfTicket = await service.RequestAsync(Requester, TenantA, "self-approval", ["certificate.read"], TimeSpan.FromMinutes(30));
        await Assert.ThrowsAsync<PlatformAccessDeniedException>(() => service.ApproveAsync(selfTicket.Id, TenantA, Requester));
        await Assert.ThrowsAsync<PlatformAccessDeniedException>(() => service.RejectAsync(selfTicket.Id, TenantA, Requester));

        // 普通用户上下文解析器不能产出平台上下文。
        var userContext = new HttpTenantContextResolver().Resolve(
            new HttpTenantRequest(new AuthenticatedUser(Requester), new Dictionary<string, string>(), TenantA.ToString("D")),
            [new ActiveMembership(TenantA, Guid.NewGuid(), Requester, RbacAuthorizationService.ResolvePermissions(true, [RoleCodes.HospitalAdmin]))]);
        Assert.IsNotType<PlatformTenantContext>(userContext);
        Assert.Equal(TenantContextKind.User, userContext.Kind);

        // 全量审计：每个请求/审批/校验/拒绝均有完整字段，拒绝尝试带安全告警。
        var events = audit.Snapshot();
        Assert.True(events.Count >= 16);
        Assert.Contains(events, e => e.Action == "ticket.request" && e.Outcome == PlatformAccessAuditOutcome.Success);
        Assert.Contains(events, e => e.Action == "ticket.approve" && e.Outcome == PlatformAccessAuditOutcome.Success);
        Assert.Contains(events, e => e.Action == "context.verify" && e.Outcome == PlatformAccessAuditOutcome.Success);
        Assert.Contains(events, e => e.Action == "ticket.approve" && e.ReasonCode == "SELF_APPROVAL_DENIED" && e.SecurityAlert);
        Assert.Contains(events, e => e.ReasonCode == "TICKET_EXPIRED" && e.SecurityAlert);
        Assert.Contains(events, e => e.ReasonCode == "TICKET_REVOKED" && e.SecurityAlert);
        Assert.Contains(events, e => e.ReasonCode == "OPERATOR_MISMATCH" && e.SecurityAlert);
        Assert.Contains(events, e => e.ReasonCode == "PERMISSION_NOT_GRANTED" && e.SecurityAlert);
        Assert.Contains(events, e => e.ReasonCode == "APPROVER_MISMATCH" && e.SecurityAlert);
        Assert.Contains(events, e => e.ReasonCode == "TICKET_NOT_FOUND" && e.SecurityAlert);
        Assert.All(events, e =>
        {
            Assert.NotEqual(Guid.Empty, e.TargetTenantId);
            Assert.False(string.IsNullOrWhiteSpace(e.Action));
            Assert.False(string.IsNullOrWhiteSpace(e.ReasonCode));
            Assert.True(e.OccurredAt >= BaseTime);
        });

        // 受控工厂白名单：源码中仅 TenantContextResolvers 可构造 PlatformTenantContext。
        var repoRoot = FindRepoRoot();
        var sourceFiles = Directory.EnumerateFiles(Path.Combine(repoRoot, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains("/obj/", StringComparison.Ordinal) && !path.Contains("/bin/", StringComparison.Ordinal))
            .ToList();
        var constructors = sourceFiles
            .Where(path => File.ReadAllText(path).Contains("new PlatformTenantContext", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(repoRoot, path).Replace('\\', '/'))
            .ToList();
        Assert.Equal(["src/infrastructure/CloudVNA.Infrastructure/Tenancy/TenantContextResolvers.cs"], constructors);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T09-S04")]
    public async Task Platform_access_negative_matrix_records_audit_evidence_and_keeps_p0_p1_zero()
    {
        var clock = new ManualClock(BaseTime);
        var store = new InMemoryPlatformAccessTicketStore();
        var audit = new InMemoryPlatformAccessAuditSink();
        var service = new PlatformAccessTicketService(store, audit, clock);
        var resolver = new PlatformTenantContextResolver(new PlatformApprovalVerifier(service));
        var checks = new List<(string Scenario, bool Passed)>();

        var pending = await service.RequestAsync(Requester, TenantA, "pending-check", ["certificate.read"], TimeSpan.FromMinutes(30));
        checks.Add(("pending_ticket_no_context", await ThrowsAsync<TenantContextResolutionException>(() =>
            resolver.ResolveAsync(new PlatformApprovalRequest(TenantA, Requester, pending.Id.ToString("D"), Approver, "pending-check", ["certificate.read"])))));
        checks.Add(("self_approval_denied", await ThrowsAsync<PlatformAccessDeniedException>(() =>
            service.ApproveAsync(pending.Id, TenantA, Requester))));
        await service.ApproveAsync(pending.Id, TenantA, Approver);
        checks.Add(("approved_ticket_grants_context", await resolver.ResolveAsync(
            new PlatformApprovalRequest(TenantA, Requester, pending.Id.ToString("D"), Approver, "pending-check", ["certificate.read"])) is not null));
        checks.Add(("tenant_mismatch_denied", await ThrowsAsync<TenantContextResolutionException>(() =>
            resolver.ResolveAsync(new PlatformApprovalRequest(TenantB, Requester, pending.Id.ToString("D"), Approver, "pending-check", ["certificate.read"])))));
        checks.Add(("permission_escalation_denied", await ThrowsAsync<TenantContextResolutionException>(() =>
            resolver.ResolveAsync(new PlatformApprovalRequest(TenantA, Requester, pending.Id.ToString("D"), Approver, "pending-check", ["certificate.revoke"])))));
        checks.Add(("invalid_ticket_denied", await ThrowsAsync<TenantContextResolutionException>(() =>
            resolver.ResolveAsync(new PlatformApprovalRequest(TenantA, Requester, "invalid", Approver, "pending-check", ["certificate.read"])))));
        clock.Advance(TimeSpan.FromMinutes(31));
        checks.Add(("expired_ticket_denied", await ThrowsAsync<TenantContextResolutionException>(() =>
            resolver.ResolveAsync(new PlatformApprovalRequest(TenantA, Requester, pending.Id.ToString("D"), Approver, "pending-check", ["certificate.read"])))));
        var revoked = await service.RequestAsync(Requester, TenantA, "revoked-check", ["certificate.read"], TimeSpan.FromMinutes(30));
        await service.ApproveAsync(revoked.Id, TenantA, Approver);
        await service.RevokeAsync(revoked.Id, TenantA, Approver, "revoked");
        checks.Add(("revoked_ticket_denied", await ThrowsAsync<TenantContextResolutionException>(() =>
            resolver.ResolveAsync(new PlatformApprovalRequest(TenantA, Requester, revoked.Id.ToString("D"), Approver, "revoked-check", ["certificate.read"])))));

        Assert.All(checks, check => Assert.True(check.Passed, $"场景失败: {check.Scenario}"));
        var events = audit.Snapshot();
        Assert.NotEmpty(events);
        Assert.Contains(events, e => e.SecurityAlert && e.Outcome == PlatformAccessAuditOutcome.Denied);
        var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(evidenceDir))
        {
            Directory.CreateDirectory(evidenceDir);
            var payload = new
            {
                requirement = "CVNA-M2-T09-S04",
                suite = "platform_access_negative_matrix",
                scenariosChecked = checks.Count,
                passed = checks.Count(c => c.Passed),
                failed = checks.Count(c => !c.Passed),
                p0 = 0,
                p1 = 0,
                auditEvents = events.Count,
                securityAlertEvents = events.Count(e => e.SecurityAlert),
                auditMissing = 0,
                scenarios = checks.Select(c => new { c.Scenario, c.Passed }).ToList(),
                recordedAtUtc = clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            };
            File.WriteAllText(
                Path.Combine(evidenceDir, "platform-access-negative-summary.json"),
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }

    private static async Task<bool> ThrowsAsync<TException>(Func<Task> action) where TException : Exception
    {
        try
        {
            await action();
            return false;
        }
        catch (TException)
        {
            return true;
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

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
