using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Gateways.Application;
using CloudVNA.Modules.Gateways.Contracts;
using CloudVNA.Modules.Gateways.Domain;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class GatewayRegistrationTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-4333-8333-333333333333");

    private static UserTenantContext Context(Guid tenantId, params string[] roles) =>
        new(tenantId, UserId, Guid.NewGuid(), RbacAuthorizationService.ResolvePermissions(true, roles));

    private static readonly string ValidFingerprint = new('a', 64);

    [Fact]
    [Trait("Requirement", "CVNA-M2-T04-S01")]
    public async Task Gateway_registration_state_machine_requires_manage_permission_and_is_tenant_scoped()
    {
        var store = new InMemoryGatewayStore();
        var service = new GatewayRegistrationService(store, new FixedClock());
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var doctorA = Context(TenantA, RoleCodes.Doctor);
        var adminB = Context(TenantB, RoleCodes.HospitalAdmin);

        await Assert.ThrowsAsync<GatewayAuthorizationException>(() =>
            service.RegisterAsync(doctorA, new GatewayRegistrationRequest("gw-unauthorized")));

        var created = await service.RegisterAsync(adminA, new GatewayRegistrationRequest("  gw-a-01  "));
        Assert.Equal("gw-a-01", created.Name);
        Assert.Equal("Active", created.Status);
        Assert.True(created.RegisteredAt > DateTimeOffset.MinValue);

        await Assert.ThrowsAsync<GatewayAuthorizationException>(() => service.SuspendAsync(doctorA, created.Id));
        var suspended = await service.SuspendAsync(adminA, created.Id);
        Assert.Equal("Suspended", suspended.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SuspendAsync(adminA, created.Id));
        var resumed = await service.ResumeAsync(adminA, created.Id);
        Assert.Equal("Active", resumed.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ResumeAsync(adminA, created.Id));

        Assert.Null(await service.GetAsync(adminB, created.Id));
        await Assert.ThrowsAsync<GatewayNotFoundException>(() => service.SuspendAsync(adminB, created.Id));
        Assert.Empty(await service.ListAsync(adminB));
        Assert.Single(await service.ListAsync(adminA));

        Assert.Throws<ArgumentException>(() => new Gateway(TenantA, Guid.NewGuid(), " ", DateTimeOffset.UtcNow));
        Assert.Equal(typeof(string), typeof(GatewayRegistrationRequest).GetProperty("Name")!.PropertyType);
        Assert.DoesNotContain(typeof(GatewayRegistrationRequest).GetProperties(), p =>
            p.Name.Contains("Tenant", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T04-S02")]
    public async Task Calling_ae_binding_is_unique_per_tenant_isolated_across_tenants_and_rejects_foreign_gateway()
    {
        var store = new InMemoryGatewayStore();
        var gateways = new GatewayRegistrationService(store, new FixedClock());
        var bindings = new CallingAeBindingService(store, new FixedClock());
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var adminB = Context(TenantB, RoleCodes.HospitalAdmin);
        var doctorA = Context(TenantA, RoleCodes.Doctor);

        var gwA1 = await gateways.RegisterAsync(adminA, new GatewayRegistrationRequest("gw-a1"));
        var gwA2 = await gateways.RegisterAsync(adminA, new GatewayRegistrationRequest("gw-a2"));
        var gwB1 = await gateways.RegisterAsync(adminB, new GatewayRegistrationRequest("gw-b1"));

        var bound = await bindings.BindAsync(adminA, new CallingAeBindingRequest(gwA1.Id, "  gateway_a "));
        Assert.Equal("GATEWAY_A", bound.CallingAeTitle);
        Assert.Equal(gwA1.Id, bound.GatewayId);

        var duplicate = await Assert.ThrowsAsync<CallingAeConflictException>(() =>
            bindings.BindAsync(adminA, new CallingAeBindingRequest(gwA2.Id, "gateway_a")));
        Assert.Equal("GATEWAY_A", duplicate.CallingAeTitle);
        Assert.Equal(409, duplicate.StatusCode);

        await Assert.ThrowsAsync<GatewayAuthorizationException>(() =>
            bindings.BindAsync(doctorA, new CallingAeBindingRequest(gwA2.Id, "GW_DOC")));
        await Assert.ThrowsAsync<GatewayNotFoundException>(() =>
            bindings.BindAsync(adminB, new CallingAeBindingRequest(gwA1.Id, "CROSS_TENANT")));

        // 跨租户可绑定相同 AE Title，且互相不可见（RLS/上下文隔离）。
        var boundB = await bindings.BindAsync(adminB, new CallingAeBindingRequest(gwB1.Id, "GATEWAY_A"));
        Assert.Equal(gwB1.Id, boundB.GatewayId);
        Assert.Single(await bindings.ListAsync(adminA));
        Assert.Single(await bindings.ListAsync(adminB));
        Assert.Equal(gwA1.Id, await bindings.ResolveGatewayIdByAeAsync(adminA, "gateway_a"));
        Assert.Equal(gwB1.Id, await bindings.ResolveGatewayIdByAeAsync(adminB, "GATEWAY_A"));

        await Assert.ThrowsAsync<ArgumentException>(() => bindings.BindAsync(adminA, new CallingAeBindingRequest(gwA2.Id, "")));
        await Assert.ThrowsAsync<ArgumentException>(() => bindings.BindAsync(adminA, new CallingAeBindingRequest(gwA2.Id, "TOO_LONG_AE_TITLE_123")));
        await Assert.ThrowsAsync<ArgumentException>(() => bindings.BindAsync(adminA, new CallingAeBindingRequest(gwA2.Id, "BAD$AE")));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T04-S03")]
    public async Task Callback_profile_whitelist_validation_rejects_illegal_values_and_stores_no_secret_fields()
    {
        var store = new InMemoryGatewayStore();
        var gateways = new GatewayRegistrationService(store, new FixedClock());
        var profiles = new GatewayCallbackProfileService(store, new FixedClock());
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var adminB = Context(TenantB, RoleCodes.HospitalAdmin);
        var gwA = await gateways.RegisterAsync(adminA, new GatewayRegistrationRequest("gw-callback"));

        var saved = await profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "cb_ae", "Callback.Hospital.Local", 2762, ValidFingerprint.ToUpperInvariant(), 8));
        Assert.Equal("CB_AE", saved.CallbackAeTitle);
        Assert.Equal("callback.hospital.local", saved.Host);
        Assert.Equal(ValidFingerprint, saved.TlsFingerprintSha256);
        Assert.Equal(8, saved.MaxConcurrency);

        var updated = await profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB_AE2", "10.20.30.40", 443, ValidFingerprint, 16));
        Assert.Equal("CB_AE2", updated.CallbackAeTitle);
        Assert.Equal("10.20.30.40", updated.Host);
        Assert.Equal(saved.Id, updated.Id);

        await Assert.ThrowsAsync<GatewayNotFoundException>(() => profiles.SaveAsync(adminB, new GatewayCallbackProfileRequest(
            gwA.Id, "CB_B", "cb.hospital.local", 443, ValidFingerprint, 4)));
        Assert.Null(await profiles.GetAsync(adminB, gwA.Id));

        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB", "http://bad-host", 443, ValidFingerprint, 4)));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB", "bad host", 443, ValidFingerprint, 4)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB", "cb.local", 0, ValidFingerprint, 4)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB", "cb.local", 65536, ValidFingerprint, 4)));
        await Assert.ThrowsAsync<ArgumentException>(() => profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB", "cb.local", 443, "not-a-fingerprint", 4)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB", "cb.local", 443, ValidFingerprint, 0)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(
            gwA.Id, "CB", "cb.local", 443, ValidFingerprint, 1025)));

        var secretNames = new[] { "secret", "password", "privatekey", "token", "credential" };
        foreach (var type in new[] { typeof(GatewayCallbackProfileRequest), typeof(GatewayRegistrationRequest), typeof(GatewayCallbackProfile), typeof(Gateway) })
        {
            Assert.DoesNotContain(type.GetProperties(), p =>
                secretNames.Any(name => p.Name.Contains(name, StringComparison.OrdinalIgnoreCase)));
        }

        foreach (var contractType in new[] { typeof(GatewayCallbackProfileRequest), typeof(GatewayRegistrationRequest) })
        {
            Assert.DoesNotContain(contractType.GetProperties(), p =>
                p.Name.Contains("Tenant", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T04-S04")]
    public async Task Registration_resume_and_tc_pki_016_cross_tenant_ae_and_callback_isolation_hold()
    {
        var store = new InMemoryGatewayStore();
        var gateways = new GatewayRegistrationService(store, new FixedClock());
        var bindings = new CallingAeBindingService(store, new FixedClock());
        var profiles = new GatewayCallbackProfileService(store, new FixedClock());
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var adminB = Context(TenantB, RoleCodes.HospitalAdmin);
        var doctorA = Context(TenantA, RoleCodes.Doctor);

        var gwA = await gateways.RegisterAsync(adminA, new GatewayRegistrationRequest("GW-HOSP-A"));
        var gwB = await gateways.RegisterAsync(adminB, new GatewayRegistrationRequest("GW-HOSP-B"));
        await bindings.BindAsync(adminA, new CallingAeBindingRequest(gwA.Id, "AE_HOSP_A"));
        await bindings.BindAsync(adminB, new CallingAeBindingRequest(gwB.Id, "AE_HOSP_A"));
        await profiles.SaveAsync(adminA, new GatewayCallbackProfileRequest(gwA.Id, "CB_A", "cb-a.local", 2762, ValidFingerprint, 4));
        await profiles.SaveAsync(adminB, new GatewayCallbackProfileRequest(gwB.Id, "CB_B", "cb-b.local", 2762, ValidFingerprint, 4));

        // 暂停/恢复保留绑定与回调 Profile。
        var suspended = await gateways.SuspendAsync(adminA, gwA.Id);
        Assert.Equal("Suspended", suspended.Status);
        Assert.Single(await bindings.ListAsync(adminA, gwA.Id));
        Assert.NotNull(await profiles.GetAsync(adminA, gwA.Id));
        await Assert.ThrowsAsync<GatewayAuthorizationException>(() => gateways.ResumeAsync(doctorA, gwA.Id));
        var resumed = await gateways.ResumeAsync(adminA, gwA.Id);
        Assert.Equal("Active", resumed.Status);

        // TC-PKI-016：同 Tenant 重复 Calling AE 拒绝；跨 Tenant 隔离不可见、不可操作。
        await Assert.ThrowsAsync<CallingAeConflictException>(() =>
            bindings.BindAsync(adminA, new CallingAeBindingRequest(gwA.Id, "ae_hosp_a")));
        Assert.Null(await gateways.GetAsync(adminB, gwA.Id));
        Assert.Null(await profiles.GetAsync(adminB, gwA.Id));
        Assert.Equal(gwB.Id, await bindings.ResolveGatewayIdByAeAsync(adminB, "AE_HOSP_A"));
        Assert.DoesNotContain(await bindings.ListAsync(adminB), b => b.GatewayId == gwA.Id);
        Assert.DoesNotContain(await gateways.ListAsync(adminB), g => g.Id == gwA.Id);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 2, 10, 0, 0, TimeSpan.Zero);
    }
}
