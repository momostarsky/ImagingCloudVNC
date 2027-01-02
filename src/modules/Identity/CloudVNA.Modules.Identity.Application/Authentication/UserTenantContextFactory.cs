using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Identity.Application.Identity;
using CloudVNA.Modules.Identity.Application.Oidc;

namespace CloudVNA.Modules.Identity.Application.Authentication;

/// <summary>
/// 从已验证 OIDC 身份 + 服务端 Membership 解析用户租户上下文：
/// 仅接受 Active Membership，忽略/拒绝任何客户端租户覆盖与伪造 MembershipId，禁止 Header/Body/Query 决定租户。
/// </summary>
public sealed class UserTenantContextFactory
{
    private readonly Func<IEnumerable<string>, IReadOnlySet<string>> _permissionResolver;

    public UserTenantContextFactory(Func<IEnumerable<string>, IReadOnlySet<string>> permissionResolver)
    {
        _permissionResolver = permissionResolver ?? throw new ArgumentNullException(nameof(permissionResolver));
    }

    public UserTenantContext CreateContext(
        OidcTokenClaims claims,
        IReadOnlyCollection<IdentityMembership> memberships,
        UntrustedRequestParameters? untrustedRequest = null,
        Guid? requestedMembershipId = null)
    {
        ArgumentNullException.ThrowIfNull(claims);
        ArgumentNullException.ThrowIfNull(memberships);
        if (claims.UserId == Guid.Empty)
            throw new IdentityAuthenticationException("INVALID_TOKEN", "令牌用户标识为空。");

        var active = memberships
            .Where(membership => membership.IsActive && membership.UserId == claims.UserId)
            .GroupBy(membership => membership.TenantId)
            .Select(group => group.First())
            .ToList();
        if (active.Count == 0)
            throw new IdentityAuthenticationException("MEMBERSHIP_REQUIRED", "当前用户没有有效租户成员关系。");

        if (requestedMembershipId.HasValue && requestedMembershipId.Value != Guid.Empty)
        {
            var match = active.Where(membership => membership.MembershipId == requestedMembershipId.Value).ToList();
            if (match.Count != 1)
                throw new IdentityAuthenticationException("FORGED_MEMBERSHIP", "请求指定的 MembershipId 不属于当前用户有效成员关系。");
            return Create(match[0], claims);
        }

        var candidates = ReadUntrustedTenantCandidates(untrustedRequest);
        if (candidates.Count > 0)
        {
            var distinct = candidates.Select(item => item.TenantId).Distinct().ToList();
            if (distinct.Count > 1)
                throw new IdentityAuthenticationException("TENANT_TAMPERED", "Header/Query/Body 候选 tenantId 不一致，已拒绝。");
            var match = active.Where(membership => membership.TenantId == distinct[0]).ToList();
            if (match.Count != 1)
                throw new IdentityAuthenticationException("TENANT_TAMPERED", "候选 tenantId 与当前用户有效 Membership 不匹配，已拒绝。");
            return Create(match[0], claims);
        }

        return active.Count == 1
            ? Create(active[0], claims)
            : throw new IdentityAuthenticationException("TENANT_SELECTION_REQUIRED", "用户有效 Membership 为 0 个或多个，必须提供可校验的候选租户。");
    }

    private static List<(string Source, Guid TenantId)> ReadUntrustedTenantCandidates(UntrustedRequestParameters? request)
    {
        var result = new List<(string, Guid)>();
        if (request is null) return result;
        AddCandidate(request.HeaderTenantId, "Header.X-Tenant-Id", result);
        AddCandidate(request.QueryTenantId, "Query.tenantId", result);
        AddCandidate(request.BodyTenantId, "Body.tenantId", result);
        return result;
    }

    private static void AddCandidate(string? raw, string source, List<(string, Guid)> target)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        if (!Guid.TryParse(raw, out var tenantId) || tenantId == Guid.Empty)
            throw new IdentityAuthenticationException("TENANT_TAMPERED", $"{source} 非法；候选 tenantId 不能作为租户授权依据。");
        target.Add((source, tenantId));
    }

    private UserTenantContext Create(IdentityMembership membership, OidcTokenClaims claims)
    {
        var permissions = _permissionResolver(membership.RoleCodes);
        return new UserTenantContext(
            membership.TenantId,
            claims.UserId,
            membership.MembershipId,
            permissions);
    }
}
