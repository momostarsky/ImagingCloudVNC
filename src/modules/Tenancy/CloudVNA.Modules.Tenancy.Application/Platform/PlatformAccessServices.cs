using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;

namespace CloudVNA.Modules.Tenancy.Application.Platform;

public sealed class PlatformAccessDeniedException : UnauthorizedAccessException
{
    public PlatformAccessDeniedException(string reasonCode, string message)
        : base(message)
    {
        ReasonCode = reasonCode;
    }

    public string ReasonCode { get; }

    public int StatusCode => 403;
}

public enum PlatformAccessAuditOutcome
{
    Success,
    Denied,
    Failure,
}

public sealed record PlatformAccessAuditEvent(
    DateTimeOffset OccurredAt,
    Guid? TicketId,
    Guid TargetTenantId,
    Guid OperatorUserId,
    Guid? ApproverUserId,
    string Action,
    PlatformAccessAuditOutcome Outcome,
    string ReasonCode,
    bool SecurityAlert,
    string? Detail = null);

public interface IPlatformAccessAuditSink
{
    Task RecordAsync(PlatformAccessAuditEvent auditEvent, CancellationToken cancellationToken = default);

    IReadOnlyList<PlatformAccessAuditEvent> Snapshot();
}

public sealed class InMemoryPlatformAccessAuditSink : IPlatformAccessAuditSink
{
    private readonly List<PlatformAccessAuditEvent> _events = [];
    private readonly object _gate = new();

    public Task RecordAsync(PlatformAccessAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _events.Add(auditEvent);
        }

        return Task.CompletedTask;
    }

    public IReadOnlyList<PlatformAccessAuditEvent> Snapshot()
    {
        lock (_gate)
        {
            return _events.ToList();
        }
    }
}

public sealed record PlatformAccessVerificationRequest(
    Guid TargetTenantId,
    Guid OperatorUserId,
    string ApprovalTicketId,
    Guid? ApproverUserId,
    string ReasonCode,
    IEnumerable<string> Permissions);

public interface IPlatformAccessTicketStore
{
    Task AddAsync(PlatformAccessTicket ticket, CancellationToken cancellationToken = default);

    Task<PlatformAccessTicket?> FindAsync(Guid tenantId, Guid ticketId, CancellationToken cancellationToken = default);

    Task SaveAsync(PlatformAccessTicket ticket, CancellationToken cancellationToken = default);
}

public sealed class InMemoryPlatformAccessTicketStore : IPlatformAccessTicketStore
{
    private readonly Dictionary<(Guid TenantId, Guid TicketId), PlatformAccessTicket> _tickets = [];
    private readonly object _gate = new();

    public Task AddAsync(PlatformAccessTicket ticket, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_tickets.TryAdd((ticket.TenantId, ticket.Id), ticket))
                throw new InvalidOperationException("工单已存在。");
        }

        return Task.CompletedTask;
    }

    public Task<PlatformAccessTicket?> FindAsync(Guid tenantId, Guid ticketId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult(_tickets.TryGetValue((tenantId, ticketId), out var ticket) ? ticket : null);
        }
    }

    public Task SaveAsync(PlatformAccessTicket ticket, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _tickets[(ticket.TenantId, ticket.Id)] = ticket;
        }

        return Task.CompletedTask;
    }
}

/// <summary>平台跨租户访问审批工单服务：申请/审批/拒绝/撤销/校验，每次成功与拒绝尝试均写审计事件。</summary>
public sealed class PlatformAccessTicketService
{
    private readonly IPlatformAccessTicketStore _store;
    private readonly IPlatformAccessAuditSink _auditSink;
    private readonly TimeProvider _timeProvider;

    public PlatformAccessTicketService(
        IPlatformAccessTicketStore store,
        IPlatformAccessAuditSink auditSink,
        TimeProvider? timeProvider = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _auditSink = auditSink ?? throw new ArgumentNullException(nameof(auditSink));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<PlatformAccessTicket> RequestAsync(
        Guid requesterUserId,
        Guid targetTenantId,
        string reasonCode,
        IEnumerable<string> permissions,
        TimeSpan? requestedDuration = null,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var ticket = new PlatformAccessTicket(
            targetTenantId,
            Guid.NewGuid(),
            requesterUserId,
            reasonCode,
            permissions,
            now,
            requestedDuration ?? TimeSpan.FromHours(1));
        await _store.AddAsync(ticket, cancellationToken).ConfigureAwait(false);
        await _auditSink.RecordAsync(
            new PlatformAccessAuditEvent(now, ticket.Id, targetTenantId, requesterUserId, null, "ticket.request", PlatformAccessAuditOutcome.Success, "REQUESTED", false),
            cancellationToken).ConfigureAwait(false);
        return ticket;
    }

    public async Task<PlatformAccessTicket> ApproveAsync(
        Guid ticketId,
        Guid targetTenantId,
        Guid approverUserId,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var ticket = await _store.FindAsync(targetTenantId, ticketId, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            await DenyAsync(now, ticketId, targetTenantId, Guid.Empty, approverUserId, "ticket.approve", "TICKET_NOT_FOUND", true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException("TICKET_NOT_FOUND", "审批工单不存在。");
        }

        if (approverUserId == ticket.RequestedBy)
        {
            await DenyAsync(now, ticketId, targetTenantId, ticket.RequestedBy, approverUserId, "ticket.approve", "SELF_APPROVAL_DENIED", true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException("SELF_APPROVAL_DENIED", "审批人与申请人相同，禁止自审批。");
        }

        try
        {
            ticket.Approve(approverUserId, now);
        }
        catch (InvalidOperationException exception)
        {
            var reasonCode = ticket.Status == PlatformAccessTicketStatus.Expired ? "TICKET_EXPIRED" : "TICKET_NOT_PENDING";
            await DenyAsync(now, ticketId, targetTenantId, ticket.RequestedBy, approverUserId, "ticket.approve", reasonCode, true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException(reasonCode, exception.Message);
        }

        await _store.SaveAsync(ticket, cancellationToken).ConfigureAwait(false);
        await _auditSink.RecordAsync(
            new PlatformAccessAuditEvent(now, ticket.Id, targetTenantId, ticket.RequestedBy, approverUserId, "ticket.approve", PlatformAccessAuditOutcome.Success, "APPROVED", false),
            cancellationToken).ConfigureAwait(false);
        return ticket;
    }

    public async Task<PlatformAccessTicket> RejectAsync(
        Guid ticketId,
        Guid targetTenantId,
        Guid approverUserId,
        string? decisionReason = null,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var ticket = await _store.FindAsync(targetTenantId, ticketId, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            await DenyAsync(now, ticketId, targetTenantId, Guid.Empty, approverUserId, "ticket.reject", "TICKET_NOT_FOUND", true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException("TICKET_NOT_FOUND", "审批工单不存在。");
        }

        if (approverUserId == ticket.RequestedBy)
        {
            await DenyAsync(now, ticketId, targetTenantId, ticket.RequestedBy, approverUserId, "ticket.reject", "SELF_APPROVAL_DENIED", true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException("SELF_APPROVAL_DENIED", "审批人与申请人相同，禁止自审批。");
        }

        try
        {
            ticket.Reject(approverUserId, now, decisionReason);
        }
        catch (InvalidOperationException exception)
        {
            await DenyAsync(now, ticketId, targetTenantId, ticket.RequestedBy, approverUserId, "ticket.reject", "TICKET_NOT_PENDING", true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException("TICKET_NOT_PENDING", exception.Message);
        }

        await _store.SaveAsync(ticket, cancellationToken).ConfigureAwait(false);
        await _auditSink.RecordAsync(
            new PlatformAccessAuditEvent(now, ticket.Id, targetTenantId, ticket.RequestedBy, approverUserId, "ticket.reject", PlatformAccessAuditOutcome.Success, "REJECTED", false),
            cancellationToken).ConfigureAwait(false);
        return ticket;
    }

    public async Task<PlatformAccessTicket> RevokeAsync(
        Guid ticketId,
        Guid targetTenantId,
        Guid revokedBy,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var ticket = await _store.FindAsync(targetTenantId, ticketId, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            await DenyAsync(now, ticketId, targetTenantId, Guid.Empty, revokedBy, "ticket.revoke", "TICKET_NOT_FOUND", true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException("TICKET_NOT_FOUND", "审批工单不存在。");
        }

        try
        {
            ticket.Revoke(revokedBy, now, reason);
        }
        catch (InvalidOperationException exception)
        {
            await DenyAsync(now, ticketId, targetTenantId, ticket.RequestedBy, revokedBy, "ticket.revoke", "TICKET_NOT_REVOCABLE", true, cancellationToken)
                .ConfigureAwait(false);
            throw new PlatformAccessDeniedException("TICKET_NOT_REVOCABLE", exception.Message);
        }

        await _store.SaveAsync(ticket, cancellationToken).ConfigureAwait(false);
        await _auditSink.RecordAsync(
            new PlatformAccessAuditEvent(now, ticket.Id, targetTenantId, ticket.RequestedBy, revokedBy, "ticket.revoke", PlatformAccessAuditOutcome.Success, "REVOKED", false),
            cancellationToken).ConfigureAwait(false);
        return ticket;
    }

    /// <summary>
    /// 校验平台访问请求是否绑定有效双人审批工单；任何拒绝尝试都写安全审计（SecurityAlert=true），
    /// 合法路径写成功审计，保证审计缺失率为 0。
    /// </summary>
    public async Task<bool> VerifyAsync(PlatformAccessVerificationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = _timeProvider.GetUtcNow();
        if (!Guid.TryParse(request.ApprovalTicketId, out var ticketId) || ticketId == Guid.Empty)
        {
            await DenyAsync(now, null, request.TargetTenantId, request.OperatorUserId, request.ApproverUserId, "context.verify", "TICKET_INVALID", true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        var ticket = await _store.FindAsync(request.TargetTenantId, ticketId, cancellationToken).ConfigureAwait(false);
        if (ticket is null)
        {
            await DenyAsync(now, ticketId, request.TargetTenantId, request.OperatorUserId, request.ApproverUserId, "context.verify", "TICKET_NOT_FOUND", true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        if (request.OperatorUserId != ticket.RequestedBy)
        {
            await DenyAsync(now, ticketId, request.TargetTenantId, request.OperatorUserId, request.ApproverUserId, "context.verify", "OPERATOR_MISMATCH", true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        if (ticket.IsExpired(now))
        {
            ticket.Expire(now);
            await _store.SaveAsync(ticket, cancellationToken).ConfigureAwait(false);
            await DenyAsync(now, ticketId, request.TargetTenantId, request.OperatorUserId, request.ApproverUserId, "context.verify", "TICKET_EXPIRED", true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        if (ticket.Status != PlatformAccessTicketStatus.Approved)
        {
            var code = ticket.Status switch
            {
                PlatformAccessTicketStatus.Pending => "TICKET_NOT_APPROVED",
                PlatformAccessTicketStatus.Rejected => "TICKET_REJECTED",
                PlatformAccessTicketStatus.Revoked => "TICKET_REVOKED",
                PlatformAccessTicketStatus.Expired => "TICKET_EXPIRED",
                _ => "TICKET_NOT_USABLE",
            };
            await DenyAsync(now, ticketId, request.TargetTenantId, request.OperatorUserId, request.ApproverUserId, "context.verify", code, true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        if (request.ApproverUserId.HasValue && request.ApproverUserId != ticket.ApprovedBy)
        {
            await DenyAsync(now, ticketId, request.TargetTenantId, request.OperatorUserId, request.ApproverUserId, "context.verify", "APPROVER_MISMATCH", true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        if (ticket.ApprovedBy is null || ticket.ApprovedBy == ticket.RequestedBy)
        {
            await DenyAsync(now, ticketId, request.TargetTenantId, request.OperatorUserId, ticket.ApprovedBy, "context.verify", "SELF_APPROVAL_DENIED", true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        var requestedPermissions = request.Permissions.Where(permission => !string.IsNullOrWhiteSpace(permission)).Select(permission => permission.Trim()).ToList();
        if (requestedPermissions.Count == 0 || requestedPermissions.Any(permission => !ticket.Permissions.Contains(permission, StringComparer.Ordinal)))
        {
            await DenyAsync(now, ticketId, request.TargetTenantId, request.OperatorUserId, request.ApproverUserId, "context.verify", "PERMISSION_NOT_GRANTED", true, cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        await _auditSink.RecordAsync(
            new PlatformAccessAuditEvent(now, ticket.Id, request.TargetTenantId, request.OperatorUserId, ticket.ApprovedBy, "context.verify", PlatformAccessAuditOutcome.Success, "APPROVED", false),
            cancellationToken).ConfigureAwait(false);
        return true;
    }

    private Task DenyAsync(
        DateTimeOffset now,
        Guid? ticketId,
        Guid targetTenantId,
        Guid operatorUserId,
        Guid? approverUserId,
        string action,
        string reasonCode,
        bool securityAlert,
        CancellationToken cancellationToken) =>
        _auditSink.RecordAsync(
            new PlatformAccessAuditEvent(now, ticketId, targetTenantId, operatorUserId, approverUserId, action, PlatformAccessAuditOutcome.Denied, reasonCode, securityAlert),
            cancellationToken);
}

/// <summary>平台运维 DB 会话绑定：仅在已验证的 PlatformTenantContext 上生成事务级 GUC 设置。</summary>
public static class PlatformOpsSessionSettings
{
    public const string PlatformOpsRole = "cvna_platform_ops";
    public const string PlatformOpsSetting = "app.platform_ops";
    public const string PlatformTicketSetting = "app.platform_ticket";
    public const string TenantSetting = "app.tenant_id";

    public static IReadOnlyDictionary<string, string> Create(PlatformTenantContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.ApproverUserId.HasValue || context.ApproverUserId == context.OperatorUserId)
            throw new PlatformAccessDeniedException("SELF_APPROVAL_DENIED", "平台运维上下文缺少独立审批人，禁止绑定平台数据库会话。");
        if (string.IsNullOrWhiteSpace(context.ApprovalTicketId))
            throw new PlatformAccessDeniedException("TICKET_INVALID", "平台运维上下文缺少审批工单号。");
        if (context.TenantId == Guid.Empty)
            throw new PlatformAccessDeniedException("TENANT_INVALID", "平台运维上下文缺少目标租户。");

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PlatformOpsSetting] = "on",
            [PlatformTicketSetting] = context.ApprovalTicketId,
            [TenantSetting] = context.TenantId.ToString("D"),
        };
    }
}
