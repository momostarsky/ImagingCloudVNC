using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Gateways.Domain;
using CloudVNA.Modules.Identity.Domain;
using CloudVNA.Modules.Tenancy.Application.Rbac;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Admin;

public sealed class AdminPortalAuthorizationException(string permissionCode)
    : UnauthorizedAccessException($"缺少所需权限：{permissionCode}")
{
    public string PermissionCode { get; } = permissionCode;

    public int StatusCode => 403;
}

public sealed record AdminMemberView(Guid Id, Guid UserId, string Status, IReadOnlyList<string> Roles);

public sealed record AdminGatewayView(Guid Id, string Name, string Status, DateTimeOffset RegisteredAt);

public sealed record AdminCertificateView(
    Guid Id,
    Guid GatewayId,
    string Status,
    string DerSha256,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    DateTimeOffset? OverlapUntil);

public sealed record AdminPortalCapabilities(
    bool CanManageMembers,
    bool CanManageGateways,
    bool CanIssueCertificates,
    bool CanRevokeCertificates);

public interface IAdminPortalQuery
{
    Task<IReadOnlyList<AdminMemberView>> ListMembersAsync(ITenantContext context, CancellationToken cancellationToken = default);

    Task<AdminMemberView?> FindMemberAsync(ITenantContext context, Guid memberId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdminGatewayView>> ListGatewaysAsync(ITenantContext context, CancellationToken cancellationToken = default);

    Task<AdminGatewayView?> FindGatewayAsync(ITenantContext context, Guid gatewayId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdminCertificateView>> ListCertificatesAsync(ITenantContext context, CancellationToken cancellationToken = default);

    Task<AdminCertificateView?> FindCertificateAsync(ITenantContext context, Guid certificateId, CancellationToken cancellationToken = default);

    AdminPortalCapabilities GetCapabilities(ITenantContext context);
}

/// <summary>ApiHost 管理基础页数据服务：所有查询均要求显式权限并强制当前租户过滤，跨租户资源返回 null（页面 404）。</summary>
public sealed class AdminPortalService : IAdminPortalQuery
{
    public const string MemberReadPermission = "member.read";
    public const string GatewayReadPermission = "gateway.read";
    public const string CertificateReadPermission = "certificate.read";

    private readonly CloudVnaDbContext _context;

    public AdminPortalService(CloudVnaDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<IReadOnlyList<AdminMemberView>> ListMembersAsync(ITenantContext context, CancellationToken cancellationToken = default)
    {
        Require(context, MemberReadPermission);
        var memberships = await _context.Memberships.AsNoTracking()
            .Where(member => member.TenantId == context.TenantId)
            .OrderBy(member => member.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var assignments = await _context.RoleAssignments.AsNoTracking()
            .Where(assignment => assignment.TenantId == context.TenantId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var rolesByMembership = assignments
            .GroupBy(assignment => assignment.MembershipId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group.Select(assignment => assignment.RoleCode).OrderBy(code => code, StringComparer.Ordinal).ToList());
        return memberships
            .Select(member => new AdminMemberView(
                member.Id,
                member.UserId,
                member.Status.ToString(),
                rolesByMembership.TryGetValue(member.Id, out var roles) ? roles : []))
            .ToList();
    }

    public async Task<AdminMemberView?> FindMemberAsync(ITenantContext context, Guid memberId, CancellationToken cancellationToken = default)
    {
        Require(context, MemberReadPermission);
        var member = await _context.Memberships.AsNoTracking()
            .Where(item => item.TenantId == context.TenantId && item.Id == memberId)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (member is null)
        {
            return null;
        }

        var roles = await _context.RoleAssignments.AsNoTracking()
            .Where(assignment => assignment.TenantId == context.TenantId && assignment.MembershipId == memberId)
            .Select(assignment => assignment.RoleCode)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new AdminMemberView(member.Id, member.UserId, member.Status.ToString(), roles.OrderBy(code => code, StringComparer.Ordinal).ToList());
    }

    public async Task<IReadOnlyList<AdminGatewayView>> ListGatewaysAsync(ITenantContext context, CancellationToken cancellationToken = default)
    {
        Require(context, GatewayReadPermission);
        var gateways = await _context.Gateways.AsNoTracking()
            .Where(gateway => gateway.TenantId == context.TenantId)
            .OrderBy(gateway => gateway.Name)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return gateways.Select(ToView).ToList();
    }

    public async Task<AdminGatewayView?> FindGatewayAsync(ITenantContext context, Guid gatewayId, CancellationToken cancellationToken = default)
    {
        Require(context, GatewayReadPermission);
        var gateway = await _context.Gateways.AsNoTracking()
            .Where(item => item.TenantId == context.TenantId && item.Id == gatewayId)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return gateway is null ? null : ToView(gateway);
    }

    public async Task<IReadOnlyList<AdminCertificateView>> ListCertificatesAsync(ITenantContext context, CancellationToken cancellationToken = default)
    {
        Require(context, CertificateReadPermission);
        var credentials = await _context.CertificateCredentials.AsNoTracking()
            .Where(credential => credential.TenantId == context.TenantId)
            .OrderBy(credential => credential.NotAfter)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return credentials.Select(ToView).ToList();
    }

    public async Task<AdminCertificateView?> FindCertificateAsync(ITenantContext context, Guid certificateId, CancellationToken cancellationToken = default)
    {
        Require(context, CertificateReadPermission);
        var credential = await _context.CertificateCredentials.AsNoTracking()
            .Where(item => item.TenantId == context.TenantId && item.Id == certificateId)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return credential is null ? null : ToView(credential);
    }

    public AdminPortalCapabilities GetCapabilities(ITenantContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new AdminPortalCapabilities(
            RbacAuthorizationService.Authorize(context, "member.manage").Allowed,
            RbacAuthorizationService.Authorize(context, "gateway.manage").Allowed,
            RbacAuthorizationService.Authorize(context, "certificate.issue").Allowed,
            RbacAuthorizationService.Authorize(context, "certificate.revoke").Allowed);
    }

    private static void Require(ITenantContext context, string permissionCode)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!RbacAuthorizationService.Authorize(context, permissionCode).Allowed)
        {
            throw new AdminPortalAuthorizationException(permissionCode);
        }
    }

    private static AdminMemberView ToView(Guid id, Guid userId, string status, IReadOnlyList<string> roles) =>
        new(id, userId, status, roles);

    private static AdminGatewayView ToView(Gateway gateway) =>
        new(gateway.Id, gateway.Name, gateway.Status.ToString(), gateway.RegisteredAt);

    private static AdminCertificateView ToView(CertificateCredential credential) =>
        new(
            credential.Id,
            credential.GatewayId,
            credential.Status.ToString(),
            credential.DerSha256,
            credential.NotBefore,
            credential.NotAfter,
            credential.OverlapUntil);
}
