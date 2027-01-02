using CloudVNA.Modules.Identity.Application.Authentication;
using CloudVNA.Modules.Identity.Application.Identity;
using CloudVNA.Modules.Identity.Application.Oidc;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using CloudVNA.Modules.Tenancy.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

public sealed class IdentityOidcTests
{
    private const string Issuer = "https://idp.local.test/realms/cloudvna";
    private const string Audience = "cloudvna-api";
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid MembershipA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid MembershipB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T02-S01")]
    public void Oidc_validator_accepts_valid_token_and_rejects_expired_forged_wrong_issuer_audience_and_alg_none()
    {
        using var provider = new LocalOidcTestProvider(Issuer, Audience);
        var options = new OidcValidationOptions(Issuer, Audience, TimeSpan.Zero);
        var validator = new OidcJwtValidator(options, new StaticOidcSigningKeyProvider([provider.GetPublicSigningKey()]));

        var valid = provider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5), jwtId: "jti-001");
        var claims = validator.Validate(valid, Now);
        Assert.Equal(UserId, claims.UserId);
        Assert.Equal(Issuer, claims.Issuer);
        Assert.Equal(Audience, claims.Audience);
        Assert.Equal("jti-001", claims.JwtId);
        Assert.Equal("RS256", claims.Algorithm);
        Assert.Equal(provider.KeyId, claims.KeyId);

        var expired = provider.CreateToken(UserId, Now.AddMinutes(-10), TimeSpan.FromMinutes(1));
        Assert.Equal("INVALID_TOKEN", Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(expired, Now)).Code);

        var wrongIssuer = provider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5), issuerOverride: "https://evil.test");
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(wrongIssuer, Now));

        var wrongAudience = provider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5), audienceOverride: "other-api");
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(wrongAudience, Now));

        var notYetValid = provider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5), notBeforeOffset: TimeSpan.FromMinutes(2));
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(notYetValid, Now));

        var algNone = provider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5), algorithmOverride: "none");
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(algNone, Now));

        var parts = valid.Split('.');
        var signatureChars = parts[2].ToCharArray();
        signatureChars[10] = signatureChars[10] == 'A' ? 'B' : 'A';
        var tampered = parts[0] + "." + parts[1] + "." + new string(signatureChars);
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(tampered, Now));

        var payloadChars = parts[1].ToCharArray();
        payloadChars[10] = payloadChars[10] == 'A' ? 'B' : 'A';
        var tamperedPayload = parts[0] + "." + new string(payloadChars) + "." + parts[2];
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(tamperedPayload, Now));

        using var unknownProvider = new LocalOidcTestProvider(Issuer, Audience, keyId: "unknown-kid");
        var unknownKeyToken = unknownProvider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5));
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(unknownKeyToken, Now));

        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate("not-a-jwt", Now));
        Assert.Throws<IdentityAuthenticationException>(() => validator.Validate(null, Now));

        var jwks = provider.ExportJwksJson();
        Assert.Contains("\"kty\":\"RSA\"", jwks, StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE KEY", jwks, StringComparison.Ordinal);
        Assert.DoesNotContain("\"d\"", jwks, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T02-S02")]
    public void User_tenant_context_factory_resolves_from_membership_and_rejects_forged_or_disabled_memberships()
    {
        using var provider = new LocalOidcTestProvider(Issuer, Audience);
        var validator = new OidcJwtValidator(
            new OidcValidationOptions(Issuer, Audience, TimeSpan.Zero),
            new StaticOidcSigningKeyProvider([provider.GetPublicSigningKey()]));
        var claims = validator.Validate(provider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5)), Now);
        var factory = new UserTenantContextFactory(RolePermissionMatrix.PermissionsForRoles);
        var memberships = new[]
        {
            new IdentityMembership(TenantA, MembershipA, UserId, true, [RoleCodes.Doctor]),
            new IdentityMembership(TenantB, MembershipB, UserId, false, [RoleCodes.Doctor]),
        };

        var context = factory.CreateContext(claims, memberships);
        Assert.Equal(TenantA, context.TenantId);
        Assert.Equal(UserId, context.UserId);
        Assert.Equal(MembershipA, context.MembershipId);
        Assert.Contains("study.read", context.Permissions);
        Assert.DoesNotContain("member.manage", context.Permissions);

        var matchingCandidate = factory.CreateContext(claims, memberships, new UntrustedRequestParameters(HeaderTenantId: TenantA.ToString("D")));
        Assert.Equal(TenantA, matchingCandidate.TenantId);

        var forgedTenant = Assert.Throws<IdentityAuthenticationException>(() =>
            factory.CreateContext(claims, memberships, new UntrustedRequestParameters(HeaderTenantId: TenantB.ToString("D"))));
        Assert.Equal("TENANT_TAMPERED", forgedTenant.Code);

        var forgedQuery = Assert.Throws<IdentityAuthenticationException>(() =>
            factory.CreateContext(claims, memberships, new UntrustedRequestParameters(QueryTenantId: TenantB.ToString("D"))));
        Assert.Equal("TENANT_TAMPERED", forgedQuery.Code);

        var forgedBody = Assert.Throws<IdentityAuthenticationException>(() =>
            factory.CreateContext(claims, memberships, new UntrustedRequestParameters(BodyTenantId: TenantB.ToString("D"))));
        Assert.Equal("TENANT_TAMPERED", forgedBody.Code);

        var conflicting = Assert.Throws<IdentityAuthenticationException>(() =>
            factory.CreateContext(claims, memberships, new UntrustedRequestParameters(HeaderTenantId: TenantA.ToString("D"), BodyTenantId: TenantB.ToString("D"))));
        Assert.Equal("TENANT_TAMPERED", conflicting.Code);

        var forgedMembership = Assert.Throws<IdentityAuthenticationException>(() =>
            factory.CreateContext(claims, memberships, requestedMembershipId: Guid.NewGuid()));
        Assert.Equal("FORGED_MEMBERSHIP", forgedMembership.Code);

        var disabledOnly = Assert.Throws<IdentityAuthenticationException>(() =>
            factory.CreateContext(claims, [new IdentityMembership(TenantB, MembershipB, UserId, false, [RoleCodes.Doctor])]));
        Assert.Equal("MEMBERSHIP_REQUIRED", disabledOnly.Code);

        // 伪造角色编码被忽略，不提升权限。
        var forgedRoleContext = factory.CreateContext(
            claims,
            [new IdentityMembership(TenantA, MembershipA, UserId, true, [RoleCodes.Doctor, "ForgedSuperRole"])]);
        Assert.Equal(
            RolePermissionMatrix.PermissionsFor(RoleCodes.Doctor).OrderBy(x => x, StringComparer.Ordinal),
            forgedRoleContext.Permissions.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "CVNA-M2-T02-S03")]
    public async Task Identity_authentication_service_authenticates_end_to_end_without_logging_token_plaintext()
    {
        using var provider = new LocalOidcTestProvider(Issuer, Audience);
        var validator = new OidcJwtValidator(
            new OidcValidationOptions(Issuer, Audience, TimeSpan.Zero),
            new StaticOidcSigningKeyProvider([provider.GetPublicSigningKey()]));
        var factory = new UserTenantContextFactory(RolePermissionMatrix.PermissionsForRoles);
        var directory = new FakeDirectory(
            new IdentityMembership(TenantA, MembershipA, UserId, true, [RoleCodes.Doctor]));
        var events = new InMemoryAuthenticationEventSink();
        var service = new IdentityAuthenticationService(
            validator, factory, directory, events, new FixedTimeProvider(Now));

        var validToken = provider.CreateToken(UserId, Now, TimeSpan.FromMinutes(5), jwtId: "jti-auth-001");
        var context = await service.AuthenticateAsync(validToken);
        Assert.Equal(TenantA, context.TenantId);
        Assert.Equal(MembershipA, context.MembershipId);
        Assert.Contains("study.download", context.Permissions);

        var forgedHeader = await Assert.ThrowsAsync<IdentityAuthenticationException>(() =>
            service.AuthenticateAsync(validToken, new UntrustedRequestParameters(HeaderTenantId: TenantB.ToString("D"))));
        Assert.Equal("TENANT_TAMPERED", forgedHeader.Code);

        var expiredToken = provider.CreateToken(UserId, Now.AddMinutes(-10), TimeSpan.FromMinutes(1));
        var expired = await Assert.ThrowsAsync<IdentityAuthenticationException>(() => service.AuthenticateAsync(expiredToken));
        Assert.Equal("INVALID_TOKEN", expired.Code);

        // 日志/事件/异常中绝不出现令牌明文或签名片段。
        Assert.NotEmpty(events.Events);
        Assert.Contains(events.Events, e => e.Outcome == "Success" && e.ReasonCode == "AUTHENTICATED");
        Assert.Contains(events.Events, e => e.Outcome == "Denied" && e.ReasonCode == "TENANT_TAMPERED");
        var serializedEvents = string.Join('|', events.Events.Select(e =>
            $"{e.OccurredAt:O}|{e.Outcome}|{e.ReasonCode}|{e.UserId}|{e.TenantId}|{e.MembershipId}"));
        Assert.DoesNotContain(validToken, serializedEvents, StringComparison.Ordinal);
        Assert.DoesNotContain(expiredToken, serializedEvents, StringComparison.Ordinal);
        Assert.DoesNotContain(validToken.Split('.')[2], serializedEvents, StringComparison.Ordinal);
        Assert.DoesNotContain(validToken, expired.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(expiredToken, expired.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(validToken.Split('.')[2], expired.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(validToken, forgedHeader.Message, StringComparison.Ordinal);

        // 无成员关系用户被拒绝。
        var noMembershipService = new IdentityAuthenticationService(
            validator, factory, new FakeDirectory(), events, new FixedTimeProvider(Now));
        var noMembership = await Assert.ThrowsAsync<IdentityAuthenticationException>(() => noMembershipService.AuthenticateAsync(validToken));
        Assert.Equal("MEMBERSHIP_REQUIRED", noMembership.Code);
    }

    private sealed class FakeDirectory(params IdentityMembership[] memberships) : IIdentityMembershipDirectory
    {
        public Task<IReadOnlyCollection<IdentityMembership>> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<IdentityMembership>>(
                memberships.Where(m => m.UserId == userId).ToList());
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
