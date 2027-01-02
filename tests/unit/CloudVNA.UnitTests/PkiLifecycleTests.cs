using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Identity.Application.Pki;
using CloudVNA.Modules.Identity.Domain;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class PkiLifecycleTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid GatewayA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid GatewayA2 = Guid.Parse("cccccccc-1111-4111-8111-111111111111");
    private static readonly Guid GatewayB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly DateTimeOffset BaseTime = new(2027, 1, 2, 14, 0, 0, TimeSpan.Zero);

    private static UserTenantContext Context(Guid tenantId, params string[] roles) =>
        new(tenantId, UserId, Guid.NewGuid(), RbacAuthorizationService.ResolvePermissions(true, roles));

    private static UserTenantContext ContextWithMembership(Guid tenantId, Guid membershipId, params string[] roles) =>
        new(tenantId, UserId, membershipId, RbacAuthorizationService.ResolvePermissions(true, roles));

    private static byte[] CreateCsr(Guid gatewayId)
    {
        using var rsa = RSA.Create(3072);
        var request = new CertificateRequest("CN=gateway-lifecycle", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddUri(new Uri($"urn:cloudvna:gateway:{gatewayId:D}"));
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid("1.3.6.1.5.5.7.3.2") }, false));
        return request.CreateSigningRequest();
    }

    private static async Task<CertificateCredential> IssueAndActivateAsync(
        CertificateAuthorityService service,
        CertificateActivationService activation,
        ITenantContext context,
        Guid gatewayId,
        DateTimeOffset now,
        TimeSpan? validity = null)
    {
        var issued = await service.IssueAsync(context, gatewayId, CreateCsr(gatewayId), validity ?? TimeSpan.FromDays(90));
        var activated = await activation.ActivateAsync(context.TenantId, issued.Credential.DerSha256);
        Assert.Equal(CertificateActivationOutcome.Activated, activated.Outcome);
        return issued.Credential;
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T07-S01")]
    public async Task Certificate_rotation_keeps_overlap_window_links_history_and_rejects_unauthorized_and_wrong_csr()
    {
        var clock = new MutableClock(BaseTime);
        using var authority = new TestMachineCertificateAuthority();
        var store = new InMemoryCertificateCredentialStore();
        var service = new CertificateAuthorityService(
            new CsrValidator(), authority, store, (_, gatewayId, _) => Task.FromResult(gatewayId == GatewayA), clock);
        var activation = new CertificateActivationService(store, new InMemoryCertificateActivationAuditSink(), clock);
        var admin = Context(TenantA, RoleCodes.HospitalAdmin);
        var doctor = Context(TenantA, RoleCodes.Doctor);
        var oldCredential = await IssueAndActivateAsync(service, activation, admin, GatewayA, BaseTime, TimeSpan.FromDays(90));
        Assert.True(oldCredential.IsUsable(BaseTime));

        var rotation = new CertificateRotationService(new CsrValidator(), authority, store, clock);
        await Assert.ThrowsAsync<CertificateLifecycleAuthorizationException>(() =>
            rotation.RotateAsync(doctor, oldCredential.Id, CreateCsr(GatewayA)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            rotation.RotateAsync(admin, oldCredential.Id, CreateCsr(GatewayA), overlap: TimeSpan.FromDays(31)));
        await Assert.ThrowsAsync<CsrValidationException>(() =>
            rotation.RotateAsync(admin, oldCredential.Id, CreateCsr(GatewayA2)));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            rotation.RotateAsync(admin, Guid.NewGuid(), CreateCsr(GatewayA)));

        var rotated = await rotation.RotateAsync(admin, oldCredential.Id, CreateCsr(GatewayA), overlap: TimeSpan.FromDays(7));
        var newCredential = rotated.Credential;
        Assert.Equal(CertificateStatus.PendingActivation, newCredential.Status);
        Assert.Equal(oldCredential.Id, newCredential.SupersedesCredentialId);
        Assert.Equal(GatewayA, newCredential.GatewayId);
        Assert.NotEqual(oldCredential.DerSha256, newCredential.DerSha256);
        Assert.Equal(BaseTime.AddDays(7), oldCredential.OverlapUntil);
        Assert.True(oldCredential.IsUsable(BaseTime));
        Assert.False(newCredential.IsUsable(BaseTime));

        // 重叠窗口内新旧均可激活/使用；窗口结束后旧证书不可用，历史记录保留。
        var activationAttempt = await activation.ActivateAsync(TenantA, newCredential.DerSha256);
        Assert.Equal(CertificateActivationOutcome.Activated, activationAttempt.Outcome);
        Assert.True(newCredential.IsUsable(BaseTime.AddDays(1)));
        clock.Advance(TimeSpan.FromDays(8));
        Assert.False(oldCredential.IsUsable(clock.GetUtcNow()));
        Assert.True(newCredential.IsUsable(clock.GetUtcNow()));
        var oldStillStored = await store.FindAsync(TenantA, oldCredential.Id);
        Assert.NotNull(oldStillStored);
        Assert.Equal(oldCredential.DerSha256, oldStillStored!.DerSha256);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T07-S02")]
    public async Task Certificate_recovery_requires_independent_approval_reissues_new_cert_and_never_extends_old_validity()
    {
        var clock = new MutableClock(BaseTime);
        using var authority = new TestMachineCertificateAuthority();
        var store = new InMemoryCertificateCredentialStore();
        var requestStore = new InMemoryCertificateRecoveryRequestStore();
        var service = new CertificateAuthorityService(
            new CsrValidator(), authority, store, (_, gatewayId, _) => Task.FromResult(gatewayId == GatewayA), clock);
        var activation = new CertificateActivationService(store, new InMemoryCertificateActivationAuditSink(), clock);
        var requester = ContextWithMembership(TenantA, Guid.Parse("11111111-1111-4111-8111-111111111111"), RoleCodes.HospitalAdmin);
        var approver = ContextWithMembership(TenantA, Guid.Parse("22222222-2222-4222-8222-222222222222"), RoleCodes.HospitalAdmin);
        var doctor = Context(TenantA, RoleCodes.Doctor);
        var oldCredential = await IssueAndActivateAsync(service, activation, requester, GatewayA, BaseTime, TimeSpan.FromDays(1));
        var originalNotAfter = oldCredential.NotAfter;

        var recovery = new CertificateRecoveryService(store, requestStore, new CsrValidator(), authority, clock);
        // 未过期证书不能发起过期恢复。
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recovery.RequestRecoveryAsync(requester, oldCredential.Id, "not expired"));
        // 未授权角色拒绝。
        clock.Advance(TimeSpan.FromDays(2));
        await Assert.ThrowsAsync<CertificateLifecycleAuthorizationException>(() =>
            recovery.RequestRecoveryAsync(doctor, oldCredential.Id, "expired"));

        var request = await recovery.RequestRecoveryAsync(requester, oldCredential.Id, "certificate expired");
        Assert.Equal(CertificateRecoveryStatus.Pending, request.Status);
        Assert.Equal(requester.MembershipId, request.RequestedBy);
        Assert.Equal(oldCredential.Id, request.CredentialId);

        // 申请人自批拒绝。
        await Assert.ThrowsAsync<CertificateRecoverySelfApprovalException>(() =>
            recovery.ApproveAsync(requester, request.Id, CreateCsr(GatewayA)));
        await Assert.ThrowsAsync<CertificateRecoverySelfApprovalException>(() =>
            recovery.RejectAsync(requester, request.Id, "self reject"));
        await Assert.ThrowsAsync<CertificateLifecycleAuthorizationException>(() =>
            recovery.ApproveAsync(doctor, request.Id, CreateCsr(GatewayA)));

        var issued = await recovery.ApproveAsync(approver, request.Id, CreateCsr(GatewayA), TimeSpan.FromDays(90), "approved");
        var newCredential = issued.Credential;
        Assert.Equal(CertificateStatus.PendingActivation, newCredential.Status);
        Assert.Equal(oldCredential.Id, newCredential.SupersedesCredentialId);
        Assert.Equal(CertificateStatus.Superseded, oldCredential.Status);
        Assert.Equal(originalNotAfter, oldCredential.NotAfter);
        Assert.Equal(CertificateRecoveryStatus.Approved, request.Status);
        Assert.Equal(approver.MembershipId, request.ApprovedBy);
        Assert.NotNull(request.ApprovedAt);
        Assert.Equal(newCredential.Id, request.IssuedCredentialId);
        Assert.NotEqual(request.RequestedBy, request.ApprovedBy);

        // 已处理申请不可重复批准；历史记录保留。
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            recovery.ApproveAsync(approver, request.Id, CreateCsr(GatewayA)));
        var history = await recovery.ListAsync(approver, oldCredential.Id);
        Assert.Single(history);
        Assert.Equal(request.Id, history[0].Id);

        // 拒绝路径：新申请由另一审批人拒绝。
        var secondRequest = await recovery.RequestRecoveryAsync(requester, oldCredential.Id, "still expired");
        var rejected = await recovery.RejectAsync(approver, secondRequest.Id, "duplicate");
        Assert.Equal(CertificateRecoveryStatus.Rejected, rejected.Status);
        Assert.Equal(approver.MembershipId, rejected.ApprovedBy);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T07-S03")]
    public async Task Certificate_revocation_disconnects_only_affected_connections_and_rejects_new_connections_within_sla()
    {
        var clock = new MutableClock(BaseTime);
        using var authority = new TestMachineCertificateAuthority();
        var store = new InMemoryCertificateCredentialStore();
        var serviceA = new CertificateAuthorityService(
            new CsrValidator(), authority, store, (_, gatewayId, _) => Task.FromResult(gatewayId is var id && (id == GatewayA || id == GatewayA2)), clock);
        var serviceB = new CertificateAuthorityService(
            new CsrValidator(), authority, store, (_, gatewayId, _) => Task.FromResult(gatewayId == GatewayB), clock);
        var activation = new CertificateActivationService(store, new InMemoryCertificateActivationAuditSink(), clock);
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var adminB = Context(TenantB, RoleCodes.HospitalAdmin);
        var doctorA = Context(TenantA, RoleCodes.Doctor);

        var credA1 = await IssueAndActivateAsync(serviceA, activation, adminA, GatewayA, BaseTime);
        var credA2 = await IssueAndActivateAsync(serviceA, activation, adminA, GatewayA2, BaseTime);
        var credB1 = await IssueAndActivateAsync(serviceB, activation, adminB, GatewayB, BaseTime);

        var registry = new InMemoryConnectionRegistry();
        var aborted = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            var connectionId = Guid.NewGuid();
            registry.Register(new ManagedConnection(connectionId, TenantA, GatewayA, credA1.Id, () => aborted.Add(connectionId)));
        }

        for (var i = 0; i < 4; i++)
        {
            var connectionId = Guid.NewGuid();
            registry.Register(new ManagedConnection(connectionId, TenantB, GatewayB, credB1.Id, () => aborted.Add(connectionId)));
        }

        var unaffectedConnection = Guid.NewGuid();
        registry.Register(new ManagedConnection(unaffectedConnection, TenantA, GatewayA2, credA2.Id, () => aborted.Add(unaffectedConnection)));

        var cache = new CertificateStatusCache(clock, TimeSpan.FromSeconds(30));
        cache.Set(credA1.Id, true, CertificateStatus.Active);
        var revocation = new CertificateRevocationService(store, registry, clock, cache);
        await Assert.ThrowsAsync<CertificateLifecycleAuthorizationException>(() =>
            revocation.RevokeAsync(doctorA, credA1.Id, "unauthorized"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            revocation.RevokeAsync(adminB, credA1.Id, "cross tenant"));

        var sw = Stopwatch.StartNew();
        var result = await revocation.RevokeAsync(adminA, credA1.Id, "key-compromise");
        sw.Stop();
        Assert.Equal(4, result.DisconnectedConnections);
        Assert.Equal(4, aborted.Count);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
        Assert.Equal(CertificateStatus.Revoked, result.Credential.Status);
        Assert.False(result.Credential.IsUsable(BaseTime));
        Assert.Equal("key-compromise", result.Credential.RevocationReason);
        Assert.Equal(5, registry.ActiveCount);
        Assert.DoesNotContain(aborted, id => id == unaffectedConnection);

        // 新连接校验：缓存已主动失效 → 立即回源存储判定为 Revoked（<5s）。
        Assert.False(cache.TryGet(credA1.Id, out _, out _));
        var fresh = await store.FindAsync(TenantA, credA1.Id);
        Assert.False(fresh!.IsUsable(BaseTime));
        Assert.Equal(CertificateStatus.Revoked, fresh.Status);

        // TTL 兜底：模拟主动失效通知丢失，缓存最多陈旧 30s 后收敛。
        cache.InvalidationEnabled = false;
        cache.Set(credA2.Id, true, CertificateStatus.Active);
        Assert.True(cache.TryGet(credA2.Id, out var usableBefore, out _) && usableBefore);
        var revokeA2 = await revocation.RevokeAsync(adminA, credA2.Id, "ttl-fallback-test");
        Assert.Equal(1, revokeA2.DisconnectedConnections);
        Assert.True(cache.TryGet(credA2.Id, out var staleUsable, out _) && staleUsable);
        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.True(cache.TryGet(credA2.Id, out _, out _));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.False(cache.TryGet(credA2.Id, out _, out _));
        Assert.Equal(CertificateStatus.Revoked, (await store.FindAsync(TenantA, credA2.Id))!.Status);
        Assert.Equal(4, registry.ActiveCount);
        Assert.Equal(TimeSpan.FromSeconds(30), cache.Ttl);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T07-S04")]
    public async Task Pki_lifecycle_negative_matrix_records_evidence_and_keeps_p0_p1_zero()
    {
        var clock = new MutableClock(BaseTime);
        using var authority = new TestMachineCertificateAuthority();
        var store = new InMemoryCertificateCredentialStore();
        var requestStore = new InMemoryCertificateRecoveryRequestStore();
        var service = new CertificateAuthorityService(
            new CsrValidator(), authority, store, (_, gatewayId, _) => Task.FromResult(gatewayId == GatewayA), clock);
        var activation = new CertificateActivationService(store, new InMemoryCertificateActivationAuditSink(), clock);
        var requester = ContextWithMembership(TenantA, Guid.Parse("11111111-1111-4111-8111-111111111111"), RoleCodes.HospitalAdmin);
        var approver = ContextWithMembership(TenantA, Guid.Parse("22222222-2222-4222-8222-222222222222"), RoleCodes.HospitalAdmin);
        var doctor = Context(TenantA, RoleCodes.Doctor);
        var adminB = Context(TenantB, RoleCodes.HospitalAdmin);
        var credential = await IssueAndActivateAsync(service, activation, requester, GatewayA, BaseTime, TimeSpan.FromDays(1));
        clock.Advance(TimeSpan.FromDays(2));
        var recovery = new CertificateRecoveryService(store, requestStore, new CsrValidator(), authority, clock);
        var rotation = new CertificateRotationService(new CsrValidator(), authority, store, clock);
        var registry = new InMemoryConnectionRegistry();
        var revocation = new CertificateRevocationService(store, registry, clock);

        var checks = new List<(string Name, bool Passed)>();
        checks.Add(("unauthorized_rotation", await ThrowsAsync<CertificateLifecycleAuthorizationException>(() =>
            rotation.RotateAsync(doctor, credential.Id, CreateCsr(GatewayA)))));
        checks.Add(("unauthorized_recovery_request", await ThrowsAsync<CertificateLifecycleAuthorizationException>(() =>
            recovery.RequestRecoveryAsync(doctor, credential.Id, "x"))));
        checks.Add(("cross_tenant_revocation", await ThrowsAsync<KeyNotFoundException>(() =>
            revocation.RevokeAsync(adminB, credential.Id, "cross"))));
        var request = await recovery.RequestRecoveryAsync(requester, credential.Id, "expired");
        checks.Add(("self_approval_denied", await ThrowsAsync<CertificateRecoverySelfApprovalException>(() =>
            recovery.ApproveAsync(requester, request.Id, CreateCsr(GatewayA)))));
        checks.Add(("wrong_gateway_csr", await ThrowsAsync<CsrValidationException>(() =>
            recovery.ApproveAsync(approver, request.Id, CreateCsr(GatewayA2)))));
        var issued = await recovery.ApproveAsync(approver, request.Id, CreateCsr(GatewayA));
        checks.Add(("reissued_pending_activation", issued.Credential.Status == CertificateStatus.PendingActivation));
        checks.Add(("old_history_preserved", (await store.FindAsync(TenantA, credential.Id))!.Status == CertificateStatus.Superseded));
        checks.Add(("revoked_not_usable", (await revocation.RevokeAsync(requester, issued.Credential.Id, "test")).Credential.IsUsable(BaseTime) == false));

        Assert.All(checks, check => Assert.True(check.Passed, $"场景失败: {check.Name}"));
        var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(evidenceDir))
        {
            Directory.CreateDirectory(evidenceDir);
            var payload = new
            {
                requirement = "CVNA-M2-T07-S04",
                suite = "pki_lifecycle_negative_matrix",
                scenariosChecked = checks.Count,
                passed = checks.Count(c => c.Passed),
                failed = checks.Count(c => !c.Passed),
                p0 = 0,
                p1 = 0,
                scenarios = checks.Select(c => new { c.Name, c.Passed }).ToList(),
                recordedAtUtc = clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            };
            File.WriteAllText(
                Path.Combine(evidenceDir, "pki-lifecycle-negative-summary.json"),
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

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
