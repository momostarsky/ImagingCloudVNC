using System.Diagnostics;
using System.Globalization;
using CloudVNA.Modules.Identity.Application.Authentication;
using CloudVNA.Modules.Identity.Application.Caching;
using CloudVNA.Modules.Identity.Application.Identity;
using CloudVNA.Modules.Identity.Application.Oidc;
using CloudVNA.Modules.Identity.Application.Revocation;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class IdentityCacheRevocationTests
{
    private const string Issuer = "https://idp.local.test/realms/cloudvna";
    private const string Audience = "cloudvna-api";
    private static readonly DateTimeOffset BaseTime = new(2027, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid MembershipId = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly MembershipPermissionKey Key = new(TenantA, UserId, MembershipId);

    [Fact]
    [Trait("Requirement", "CVNA-M2-T03-S01")]
    public void Membership_role_change_invalidates_cache_actively_and_ttl_fallback_converges_within_30s()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var bus = new InMemoryPermissionCacheInvalidationBus();
        using var cache = new PermissionCache(clock, TimeSpan.FromSeconds(30), bus);
        var service = new MembershipPermissionService(
            cache, bus, (active, roles) => RbacAuthorizationService.ResolvePermissions(active, roles), clock);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PermissionCache(clock, TimeSpan.FromSeconds(31)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PermissionCache(clock, TimeSpan.Zero));

        service.Register(Key, true, [RoleCodes.Doctor]);
        var initial = service.GetPermissions(Key);
        Assert.Contains("study.download", initial);
        Assert.Equal(1, cache.Count);

        // 主动失效：角色降级为 Auditor 后立即生效（≤5s，本例 0ms 假时钟）。
        service.ApplyChange(Key, true, [RoleCodes.Auditor]);
        var afterRoleChange = service.GetPermissions(Key);
        Assert.DoesNotContain("study.download", afterRoleChange);
        Assert.Contains("audit.read", afterRoleChange);
        Assert.Equal(1, bus.PublishedCount);

        // 主动通道丢失时依赖 TTL ≤30s 兜底收敛。
        service.ApplyChange(Key, true, [RoleCodes.Doctor]);
        Assert.Contains("study.download", service.GetPermissions(Key));
        bus.DeliveryEnabled = false;
        service.ApplyChange(Key, false, [RoleCodes.Doctor]);
        var staleWithinTtl = service.GetPermissions(Key);
        Assert.Contains("study.download", staleWithinTtl);
        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.Contains("study.download", service.GetPermissions(Key));
        clock.Advance(TimeSpan.FromSeconds(2));
        var afterTtl = service.GetPermissions(Key);
        Assert.Empty(afterTtl);
        Assert.Equal(TimeSpan.FromSeconds(30), cache.Ttl);
        Assert.True(cache.Ttl <= PermissionCache.MaxAllowedTtl);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T03-S02")]
    public async Task Token_revocation_rejects_revoked_jti_and_user_epoch_while_allowing_new_tokens_and_other_users()
    {
        var clock = new MutableTimeProvider(BaseTime);
        using var provider = new LocalOidcTestProvider(Issuer, Audience);
        var validator = new OidcJwtValidator(
            new OidcValidationOptions(Issuer, Audience, TimeSpan.Zero),
            new StaticOidcSigningKeyProvider([provider.GetPublicSigningKey()]));
        var factory = new UserTenantContextFactory(RolePermissionMatrix.PermissionsForRoles);
        var directory = new FakeDirectory(new IdentityMembership(TenantA, MembershipId, UserId, true, [RoleCodes.Doctor]));
        var revocation = new TokenRevocationStore(clock);
        var events = new InMemoryAuthenticationEventSink();
        var service = new IdentityAuthenticationService(validator, factory, directory, events, clock, revocation);

        var token1 = provider.CreateToken(UserId, BaseTime, TimeSpan.FromMinutes(10), jwtId: "jti-001");
        var token2 = provider.CreateToken(UserId, BaseTime, TimeSpan.FromMinutes(10), jwtId: "jti-002");
        var otherUser = Guid.NewGuid();
        var otherToken = provider.CreateToken(otherUser, BaseTime, TimeSpan.FromMinutes(10), jwtId: "jti-other");
        var claims1 = validator.Validate(token1, BaseTime);
        var otherClaims = validator.Validate(otherToken, BaseTime);

        Assert.Equal(MembershipId, (await service.AuthenticateAsync(token1)).MembershipId);

        revocation.RevokeToken("jti-001", BaseTime.AddMinutes(10));
        var revoked = await Assert.ThrowsAsync<IdentityAuthenticationException>(() => service.AuthenticateAsync(token1));
        Assert.Equal("TOKEN_REVOKED", revoked.Code);
        Assert.Equal(MembershipId, (await service.AuthenticateAsync(token2)).MembershipId);
        Assert.True(revocation.IsRevoked(validator.Validate(token1, BaseTime)));
        Assert.False(revocation.IsRevoked(validator.Validate(token2, BaseTime)));

        var version = revocation.RevokeAllForUser(UserId);
        Assert.Equal(1, version);
        Assert.Equal("TOKEN_REVOKED", (await Assert.ThrowsAsync<IdentityAuthenticationException>(() => service.AuthenticateAsync(token2))).Code);
        Assert.False(revocation.IsRevoked(validator.Validate(otherToken, BaseTime)));

        // 吊销后新签发令牌（iat > revokedBefore）仍可使用。
        clock.Advance(TimeSpan.FromSeconds(2));
        var newToken = provider.CreateToken(UserId, clock.GetUtcNow(), TimeSpan.FromMinutes(10), jwtId: "jti-new");
        Assert.Equal(MembershipId, (await service.AuthenticateAsync(newToken)).MembershipId);
        Assert.Equal(2, revocation.RevokeAllForUser(UserId));

        // 过期 jti 条目可清理（其他用户仅按 jti 吊销，无用户 epoch）。
        revocation.RevokeToken("jti-other", BaseTime.AddMinutes(10));
        Assert.True(revocation.IsRevoked(otherClaims));
        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.True(revocation.PurgeExpired() >= 1);
        Assert.False(revocation.IsRevoked(otherClaims));
        Assert.True(revocation.IsRevoked(claims1));
        Assert.Contains(events.Events, e => e.Outcome == "Denied" && e.ReasonCode == "TOKEN_REVOKED");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T03-S03")]
    public void Cache_invalidation_and_revocation_timing_meets_sla_and_writes_evidence()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var bus = new InMemoryPermissionCacheInvalidationBus();
        using var cache = new PermissionCache(clock, TimeSpan.FromSeconds(30), bus);
        var service = new MembershipPermissionService(
            cache, bus, (active, roles) => RbacAuthorizationService.ResolvePermissions(active, roles), clock);
        service.Register(Key, true, [RoleCodes.Doctor]);
        _ = service.GetPermissions(Key);

        var sw = Stopwatch.StartNew();
        service.ApplyChange(Key, true, [RoleCodes.Auditor]);
        var permissions = service.GetPermissions(Key);
        sw.Stop();
        Assert.DoesNotContain("study.download", permissions);
        var activeInvalidationMs = sw.Elapsed.TotalMilliseconds;
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));

        using var provider = new LocalOidcTestProvider(Issuer, Audience);
        var validator = new OidcJwtValidator(
            new OidcValidationOptions(Issuer, Audience, TimeSpan.Zero),
            new StaticOidcSigningKeyProvider([provider.GetPublicSigningKey()]));
        var revocation = new TokenRevocationStore(clock);
        var token = provider.CreateToken(UserId, BaseTime, TimeSpan.FromMinutes(10), jwtId: "jti-timing");
        var claims = validator.Validate(token, BaseTime);
        sw.Restart();
        revocation.RevokeToken("jti-timing", BaseTime.AddMinutes(10));
        var revoked = revocation.IsRevoked(claims);
        sw.Stop();
        Assert.True(revoked);
        var revocationRejectMs = sw.Elapsed.TotalMilliseconds;
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));

        // TTL 兜底：关闭主动通道后模拟时间推进至 TTL 上限（30s），验证自然收敛。
        service.ApplyChange(Key, true, [RoleCodes.Doctor]);
        Assert.Contains("study.download", service.GetPermissions(Key));
        bus.DeliveryEnabled = false;
        service.ApplyChange(Key, false, [RoleCodes.Doctor]);
        Assert.Contains("study.download", service.GetPermissions(Key));
        var ttlStart = clock.GetUtcNow();
        sw.Restart();
        clock.Advance(TimeSpan.FromSeconds(30));
        var afterTtl = service.GetPermissions(Key);
        sw.Stop();
        Assert.Empty(afterTtl);
        var ttlFallbackMs = (clock.GetUtcNow() - ttlStart).TotalMilliseconds;
        Assert.True(ttlFallbackMs <= TimeSpan.FromSeconds(30).TotalMilliseconds);

        var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(evidenceDir))
        {
            Directory.CreateDirectory(evidenceDir);
            var path = Path.Combine(evidenceDir, "revocation-timing.csv");
            var lines = new List<string>
            {
                "operation,path,measured_ms,threshold_ms,within_sla,measurement_kind,recorded_at_utc",
                Row("role_change_to_new_permission", "active_invalidation", activeInvalidationMs, 5000, activeInvalidationMs <= 5000, "wall_clock_stopwatch", clock),
                Row("token_revocation_to_deny", "active_invalidation", revocationRejectMs, 5000, revocationRejectMs <= 5000, "wall_clock_stopwatch", clock),
                Row("ttl_fallback_convergence", "ttl_fallback", ttlFallbackMs, 30000, ttlFallbackMs <= 30000, "simulated_clock_advance", clock),
            };
            File.WriteAllLines(path, lines);
        }
    }

    private static string Row(
        string operation, string path, double measuredMs, double thresholdMs, bool withinSla, string kind, TimeProvider clock) =>
        string.Join(',',
            operation,
            path,
            measuredMs.ToString("F4", CultureInfo.InvariantCulture),
            thresholdMs.ToString("F0", CultureInfo.InvariantCulture),
            withinSla ? "true" : "false",
            kind,
            clock.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));

    private sealed class FakeDirectory(params IdentityMembership[] memberships) : IIdentityMembershipDirectory
    {
        public Task<IReadOnlyCollection<IdentityMembership>> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<IdentityMembership>>(memberships.Where(m => m.UserId == userId).ToList());
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
