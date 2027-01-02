using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Gateways.Application;
using CloudVNA.Modules.Gateways.Contracts;
using CloudVNA.Modules.Gateways.Domain;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class EnrollmentTokenTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-4333-8333-333333333333");

    private static UserTenantContext Context(Guid tenantId, params string[] roles) =>
        new(tenantId, UserId, Guid.NewGuid(), RbacAuthorizationService.ResolvePermissions(true, roles));

    [Fact]
    [Trait("Requirement", "CVNA-M2-T05-S01")]
    public async Task Enrollment_token_issue_stores_only_sha256_hash_and_returns_plaintext_once()
    {
        var clock = new MutableClock(new DateTimeOffset(2027, 1, 2, 11, 0, 0, TimeSpan.Zero));
        var gatewayStore = new InMemoryGatewayStore();
        var tokenStore = new InMemoryEnrollmentTokenStore();
        var gateways = new GatewayRegistrationService(gatewayStore, clock);
        var service = new EnrollmentTokenService(tokenStore, gatewayStore, clock);
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var adminB = Context(TenantB, RoleCodes.HospitalAdmin);
        var doctorA = Context(TenantA, RoleCodes.Doctor);
        var gateway = await gateways.RegisterAsync(adminA, new GatewayRegistrationRequest("gw-enroll"));

        await Assert.ThrowsAsync<GatewayAuthorizationException>(() =>
            service.IssueAsync(doctorA, gateway.Id, TimeSpan.FromMinutes(15)));
        await Assert.ThrowsAsync<GatewayNotFoundException>(() =>
            service.IssueAsync(adminB, gateway.Id, TimeSpan.FromMinutes(15)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.IssueAsync(adminA, gateway.Id, TimeSpan.Zero));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.IssueAsync(adminA, gateway.Id, TimeSpan.FromDays(8)));

        var issued = await service.IssueAsync(adminA, gateway.Id, TimeSpan.FromMinutes(15), "machine-enrollment");
        Assert.StartsWith($"cvna_enr_v1.{TenantA:D}.", issued.PlaintextToken, StringComparison.Ordinal);
        Assert.True(EnrollmentTokenFormat.TryParseTenant(issued.PlaintextToken, out var parsedTenant));
        Assert.Equal(TenantA, parsedTenant);
        var expectedHash = EnrollmentTokenFormat.ComputeHash(issued.PlaintextToken);
        Assert.Equal(expectedHash, issued.TokenHash);
        Assert.Matches("^[0-9a-f]{64}$", issued.TokenHash);
        Assert.NotEqual(issued.PlaintextToken, issued.TokenHash);
        Assert.Equal(clock.GetUtcNow().AddMinutes(15), issued.ExpiresAt);

        var stored = await tokenStore.FindByHashAsync(TenantA, expectedHash);
        Assert.NotNull(stored);
        Assert.Equal(expectedHash, stored!.TokenHash);
        Assert.Equal(gateway.Id, stored.GatewayId);
        Assert.Equal("machine-enrollment", stored.Purpose);
        Assert.Null(stored.ConsumedAt);
        Assert.Null(stored.RevokedAt);
        Assert.Null(await tokenStore.FindByHashAsync(TenantB, expectedHash));

        // 领域/存储模型不含明文令牌字段。
        Assert.DoesNotContain(typeof(EnrollmentToken).GetProperties(), p =>
            p.Name.Contains("Plaintext", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(EnrollmentToken).GetProperties(), p =>
            p.Name.Contains("Secret", StringComparison.OrdinalIgnoreCase));

        Assert.True(await service.RevokeAsync(adminA, issued.TokenId));
        var revoked = await tokenStore.FindAsync(TenantA, issued.TokenId);
        Assert.NotNull(revoked);
        Assert.True(revoked!.IsRevoked);
        Assert.False(await service.RevokeAsync(adminB, issued.TokenId));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T05-S02")]
    public async Task Enrollment_token_atomic_consume_allows_single_success_and_rejects_replay_expired_revoked()
    {
        var clock = new MutableClock(new DateTimeOffset(2027, 1, 2, 11, 30, 0, TimeSpan.Zero));
        var gatewayStore = new InMemoryGatewayStore();
        var tokenStore = new InMemoryEnrollmentTokenStore();
        var gateways = new GatewayRegistrationService(gatewayStore, clock);
        var service = new EnrollmentTokenService(tokenStore, gatewayStore, clock);
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var gateway = await gateways.RegisterAsync(adminA, new GatewayRegistrationRequest("gw-enroll-race"));

        var issued = await service.IssueAsync(adminA, gateway.Id, TimeSpan.FromMinutes(10));
        var attempts = Enumerable.Range(0, 50)
            .Select(_ => Task.Run(() => service.ConsumeAsync(issued.PlaintextToken)))
            .ToArray();
        var results = await Task.WhenAll(attempts);
        Assert.Equal(1, results.Count(r => r.Status == EnrollmentConsumeStatus.Consumed));
        Assert.Equal(49, results.Count(r => r.Status == EnrollmentConsumeStatus.AlreadyConsumed));
        Assert.Single(results, r => r.Succeeded && r.Token?.ConsumedAt is not null);
        Assert.Equal(gateway.Id, results.Single(r => r.Succeeded).Token!.GatewayId);

        var replay = await service.ConsumeAsync(issued.PlaintextToken);
        Assert.Equal(EnrollmentConsumeStatus.AlreadyConsumed, replay.Status);
        Assert.False(replay.Succeeded);

        var expiredToken = await service.IssueAsync(adminA, gateway.Id, TimeSpan.FromMinutes(5));
        clock.Advance(TimeSpan.FromMinutes(6));
        var expired = await service.ConsumeAsync(expiredToken.PlaintextToken);
        Assert.Equal(EnrollmentConsumeStatus.Expired, expired.Status);
        Assert.False(expired.Succeeded);

        var revokedToken = await service.IssueAsync(adminA, gateway.Id, TimeSpan.FromMinutes(10));
        Assert.True(await service.RevokeAsync(adminA, revokedToken.TokenId));
        var revoked = await service.ConsumeAsync(revokedToken.PlaintextToken);
        Assert.Equal(EnrollmentConsumeStatus.Revoked, revoked.Status);
        Assert.False(revoked.Succeeded);

        Assert.Equal(EnrollmentConsumeStatus.NotFound, (await service.ConsumeAsync("not-a-token")).Status);
        Assert.Equal(EnrollmentConsumeStatus.NotFound, (await service.ConsumeAsync(null)).Status);
        Assert.Equal(EnrollmentConsumeStatus.NotFound, (await service.ConsumeAsync(
            $"cvna_enr_v1.{Guid.NewGuid():D}.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")).Status);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T05-S03")]
    public async Task Enrollment_token_race_50_concurrency_single_success_and_writes_evidence()
    {
        var clock = new MutableClock(new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero));
        var gatewayStore = new InMemoryGatewayStore();
        var tokenStore = new InMemoryEnrollmentTokenStore();
        var gateways = new GatewayRegistrationService(gatewayStore, clock);
        var service = new EnrollmentTokenService(tokenStore, gatewayStore, clock);
        var adminA = Context(TenantA, RoleCodes.HospitalAdmin);
        var gateway = await gateways.RegisterAsync(adminA, new GatewayRegistrationRequest("gw-race-evidence"));
        var issued = await service.IssueAsync(adminA, gateway.Id, TimeSpan.FromMinutes(10));

        var sw = Stopwatch.StartNew();
        var results = await Task.WhenAll(Enumerable.Range(0, 50)
            .Select(_ => Task.Run(() => service.ConsumeAsync(issued.PlaintextToken))));
        sw.Stop();
        var successes = results.Count(r => r.Status == EnrollmentConsumeStatus.Consumed);
        var rejected = results.Count(r => r.Status == EnrollmentConsumeStatus.AlreadyConsumed);
        Assert.Equal(1, successes);
        Assert.Equal(49, rejected);

        var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(evidenceDir))
        {
            Directory.CreateDirectory(evidenceDir);
            var payload = new
            {
                test = "unit_inmemory_atomic_consume",
                requirement = "CVNA-M2-T05-S03",
                attempts = 50,
                successes,
                rejectedAlreadyConsumed = rejected,
                elapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 4),
                recordedAtUtc = clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                tokenHashPrefix = issued.TokenHash[..12],
            };
            File.WriteAllText(
                Path.Combine(evidenceDir, "token-race-50-unit.json"),
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
