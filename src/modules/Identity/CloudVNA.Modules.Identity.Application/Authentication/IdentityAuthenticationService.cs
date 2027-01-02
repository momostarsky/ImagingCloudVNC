using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Identity.Application.Identity;
using CloudVNA.Modules.Identity.Application.Oidc;
using CloudVNA.Modules.Identity.Application.Revocation;

namespace CloudVNA.Modules.Identity.Application.Authentication;

/// <summary>OIDC 认证编排：验签 → 吊销校验 → 解析 Membership → 构建 UserTenantContext；日志/事件脱敏且不含令牌明文。</summary>
public sealed class IdentityAuthenticationService
{
    private readonly OidcJwtValidator _validator;
    private readonly UserTenantContextFactory _factory;
    private readonly IIdentityMembershipDirectory _directory;
    private readonly IAuthenticationEventSink? _eventSink;
    private readonly TimeProvider _timeProvider;
    private readonly ITokenRevocationChecker? _revocationChecker;

    public IdentityAuthenticationService(
        OidcJwtValidator validator,
        UserTenantContextFactory factory,
        IIdentityMembershipDirectory directory,
        IAuthenticationEventSink? eventSink = null,
        TimeProvider? timeProvider = null,
        ITokenRevocationChecker? revocationChecker = null)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        _eventSink = eventSink;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _revocationChecker = revocationChecker;
    }

    public async Task<UserTenantContext> AuthenticateAsync(
        string? bearerToken,
        UntrustedRequestParameters? untrustedRequest = null,
        Guid? requestedMembershipId = null,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        OidcTokenClaims claims;
        try
        {
            claims = _validator.Validate(bearerToken, now);
        }
        catch (IdentityAuthenticationException exception)
        {
            _eventSink?.Record(new AuthenticationEvent(now, "Denied", exception.Code, null, null, null));
            throw;
        }

        if (_revocationChecker?.IsRevoked(claims) == true)
        {
            const string revokedCode = "TOKEN_REVOKED";
            _eventSink?.Record(new AuthenticationEvent(now, "Denied", revokedCode, claims.UserId, null, null));
            throw new IdentityAuthenticationException(revokedCode, "访问令牌已被吊销。");
        }

        try
        {
            var memberships = await _directory.FindByUserIdAsync(claims.UserId, cancellationToken).ConfigureAwait(false);
            var context = _factory.CreateContext(claims, memberships, untrustedRequest, requestedMembershipId);
            _eventSink?.Record(new AuthenticationEvent(
                now, "Success", "AUTHENTICATED", context.UserId, context.TenantId, context.MembershipId));
            return context;
        }
        catch (IdentityAuthenticationException exception)
        {
            _eventSink?.Record(new AuthenticationEvent(
                now, "Denied", exception.Code, claims.UserId, null, null));
            throw;
        }
    }
}
