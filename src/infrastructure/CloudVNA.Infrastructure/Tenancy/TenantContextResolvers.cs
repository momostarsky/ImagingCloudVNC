using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Infrastructure.Tenancy;

public sealed class TenantContextResolutionException(string message) : InvalidOperationException(message);

public sealed record AuthenticatedUser(Guid UserId);
/// <summary>Headers/BodyTenantId 均不可信，仅作为候选租户与 Membership 归属核对。</summary>
public sealed record HttpTenantRequest(AuthenticatedUser Principal, IReadOnlyDictionary<string, string> Headers, string? BodyTenantId = null);
public sealed record ActiveMembership(Guid TenantId, Guid MembershipId, Guid UserId, IEnumerable<string> Permissions, bool IsActive = true);

public sealed class HttpTenantContextResolver
{
    public const string TenantHeaderName = "X-Tenant-Id";

    public UserTenantContext Resolve(HttpTenantRequest request, IReadOnlyCollection<ActiveMembership> memberships)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(memberships);
        if (request.Principal is null || request.Principal.UserId == Guid.Empty)
            throw new TenantContextResolutionException("未认证用户，拒绝构建用户上下文。");
        var candidate = ReadCandidate(request);
        var active = memberships
            .Where(m => m.IsActive && m.UserId == request.Principal.UserId)
            .GroupBy(m => m.TenantId).Select(g => g.First()).ToList();
        if (candidate.HasValue)
        {
            var match = active.Where(m => m.TenantId == candidate.Value).ToList();
            if (match.Count != 1)
                throw new TenantContextResolutionException("候选 tenantId 与当前用户有效 Membership 不匹配，已拒绝。");
            return Create(match[0], request.Principal.UserId);
        }
        return active.Count == 1
            ? Create(active[0], request.Principal.UserId)
            : throw new TenantContextResolutionException("用户有效 Membership 为 0 个或多个，必须提供可校验的候选租户。");
    }

    private static Guid? ReadCandidate(HttpTenantRequest request)
    {
        Guid? header = null;
        foreach (var (key, value) in request.Headers)
            if (string.Equals(key, TenantHeaderName, StringComparison.OrdinalIgnoreCase))
            { header = ParseCandidate(value, TenantHeaderName); break; }
        Guid? body = string.IsNullOrWhiteSpace(request.BodyTenantId) ? null : ParseCandidate(request.BodyTenantId, "Body.tenantId");
        if (header.HasValue && body.HasValue && header.Value != body.Value)
            throw new TenantContextResolutionException("Header 与 Body 的候选 tenantId 不一致，已拒绝。");
        return header ?? body;
    }

    private static Guid ParseCandidate(string? value, string source) =>
        Guid.TryParse(value, out var tenantId) && tenantId != Guid.Empty
            ? tenantId
            : throw new TenantContextResolutionException($"{source} 非法；候选 tenantId 不能作为租户授权依据。");

    private static UserTenantContext Create(ActiveMembership membership, Guid userId) =>
        new(membership.TenantId, userId, membership.MembershipId, membership.Permissions);
}

/// <summary>Worker 仅从持久化作业记录恢复租户归属，不信任消息体自报 tenantId。</summary>
public sealed record PersistedWorkerJob(Guid TenantId, Guid? JobId = null, Guid? SourceEventId = null, Guid? GatewayId = null, IEnumerable<string>? Permissions = null);

public static class WorkerTenantContextResolver
{
    public static SystemJobTenantContext Resolve(PersistedWorkerJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        return job.TenantId == Guid.Empty
            ? throw new TenantContextResolutionException("Worker 作业缺少持久化租户归属，拒绝执行。")
            : new SystemJobTenantContext(job.TenantId, job.JobId, job.SourceEventId, job.GatewayId, job.Permissions);
    }
}

public sealed record PlatformApprovalRequest(Guid TargetTenantId, Guid OperatorUserId, string ApprovalTicketId, Guid? ApproverUserId, string ReasonCode, IEnumerable<string> Permissions);
public interface IPlatformApprovalVerifier
{
    Task<bool> IsApprovedAsync(PlatformApprovalRequest request, CancellationToken cancellationToken = default);
}

/// <summary>专用平台运维构造器；普通 HTTP/Worker 中间件不得调用。</summary>
public sealed class PlatformTenantContextResolver(IPlatformApprovalVerifier verifier)
{
    private readonly IPlatformApprovalVerifier _verifier = verifier ?? throw new ArgumentNullException(nameof(verifier));

    public async Task<PlatformTenantContext> ResolveAsync(PlatformApprovalRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.ApproverUserId.HasValue && request.ApproverUserId == request.OperatorUserId)
            throw new TenantContextResolutionException("审批人与操作人相同，禁止构造平台上下文。");
        if (!await _verifier.IsApprovedAsync(request, cancellationToken).ConfigureAwait(false))
            throw new TenantContextResolutionException("审批工单未通过校验，禁止构造平台上下文。");
        return new PlatformTenantContext(request.TargetTenantId, request.OperatorUserId, request.ApprovalTicketId, request.ReasonCode, request.Permissions, request.ApproverUserId);
    }
}
