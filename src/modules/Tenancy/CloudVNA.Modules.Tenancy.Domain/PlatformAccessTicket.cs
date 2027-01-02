using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Tenancy.Domain;

public enum PlatformAccessTicketStatus
{
    Pending,
    Approved,
    Rejected,
    Revoked,
    Expired,
}

/// <summary>
/// 平台跨租户访问审批工单：绑定目标租户、申请人、原因码、权限集合与有效期；
/// 必须由独立审批人批准（禁止自批），批准后限时有效，可撤销或过期。
/// </summary>
public sealed class PlatformAccessTicket : TenantScopedEntity
{
    public static readonly TimeSpan MaxRequestedDuration = TimeSpan.FromHours(4);

    private readonly List<string> _permissions = [];

    private PlatformAccessTicket()
    {
    }

    public PlatformAccessTicket(
        Guid tenantId,
        Guid id,
        Guid requestedBy,
        string reasonCode,
        IEnumerable<string> permissions,
        DateTimeOffset requestedAt,
        TimeSpan requestedDuration) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id 不能为空。", nameof(id));
        if (requestedBy == Guid.Empty) throw new ArgumentException("RequestedBy 不能为空。", nameof(requestedBy));
        if (string.IsNullOrWhiteSpace(reasonCode) || reasonCode.Trim().Length > 128)
            throw new ArgumentException("原因码必须为 1-128 位非空字符串。", nameof(reasonCode));
        if (requestedDuration <= TimeSpan.Zero || requestedDuration > MaxRequestedDuration)
            throw new ArgumentOutOfRangeException(nameof(requestedDuration), "工单有效期必须大于 0 且不超过 4 小时。");
        ArgumentNullException.ThrowIfNull(permissions);
        var normalized = permissions
            .Where(permission => !string.IsNullOrWhiteSpace(permission))
            .Select(permission => permission.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(permission => permission, StringComparer.Ordinal)
            .ToList();
        if (normalized.Count == 0)
            throw new ArgumentException("工单至少需要一个权限点。", nameof(permissions));

        Id = id;
        RequestedBy = requestedBy;
        ReasonCode = reasonCode.Trim();
        _permissions.AddRange(normalized);
        RequestedAt = requestedAt;
        ExpiresAt = requestedAt.Add(requestedDuration);
        Status = PlatformAccessTicketStatus.Pending;
    }

    public Guid Id { get; private set; }

    public PlatformAccessTicketStatus Status { get; private set; }

    public Guid RequestedBy { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public string ReasonCode { get; private set; } = string.Empty;

    public IReadOnlyList<string> Permissions => _permissions;

    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public Guid? RejectedBy { get; private set; }

    public DateTimeOffset? RejectedAt { get; private set; }

    public Guid? RevokedBy { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? DecisionReason { get; private set; }

    public bool IsExpired(DateTimeOffset now) => Status == PlatformAccessTicketStatus.Approved && now >= ExpiresAt;

    public bool IsUsable(DateTimeOffset now) => Status == PlatformAccessTicketStatus.Approved && now < ExpiresAt;

    public void Approve(Guid approverUserId, DateTimeOffset now)
    {
        if (approverUserId == Guid.Empty) throw new ArgumentException("审批人不能为空。", nameof(approverUserId));
        if (approverUserId == RequestedBy)
            throw new InvalidOperationException("审批人与申请人相同，禁止自审批。");
        if (Status != PlatformAccessTicketStatus.Pending)
            throw new InvalidOperationException("只有 Pending 工单可以审批。");
        if (now >= ExpiresAt)
        {
            Status = PlatformAccessTicketStatus.Expired;
            throw new InvalidOperationException("工单已超过申请有效期，禁止审批。");
        }

        Status = PlatformAccessTicketStatus.Approved;
        ApprovedBy = approverUserId;
        ApprovedAt = now;
    }

    public void Reject(Guid approverUserId, DateTimeOffset now, string? decisionReason = null)
    {
        if (approverUserId == Guid.Empty) throw new ArgumentException("审批人不能为空。", nameof(approverUserId));
        if (approverUserId == RequestedBy)
            throw new InvalidOperationException("审批人与申请人相同，禁止自审批。");
        if (Status != PlatformAccessTicketStatus.Pending)
            throw new InvalidOperationException("只有 Pending 工单可以拒绝。");
        if (decisionReason is { Length: > 256 })
            throw new ArgumentException("决策原因不得超过 256 位。", nameof(decisionReason));

        Status = PlatformAccessTicketStatus.Rejected;
        RejectedBy = approverUserId;
        RejectedAt = now;
        DecisionReason = string.IsNullOrWhiteSpace(decisionReason) ? null : decisionReason.Trim();
    }

    public void Revoke(Guid revokedBy, DateTimeOffset now, string? reason = null)
    {
        if (revokedBy == Guid.Empty) throw new ArgumentException("撤销人不能为空。", nameof(revokedBy));
        if (Status is not (PlatformAccessTicketStatus.Approved or PlatformAccessTicketStatus.Pending))
            throw new InvalidOperationException("只有 Pending/Approved 工单可以撤销。");
        if (reason is { Length: > 256 })
            throw new ArgumentException("撤销原因不得超过 256 位。", nameof(reason));

        Status = PlatformAccessTicketStatus.Revoked;
        RevokedBy = revokedBy;
        RevokedAt = now;
        DecisionReason = string.IsNullOrWhiteSpace(reason) ? DecisionReason : reason.Trim();
    }

    public void Expire(DateTimeOffset now)
    {
        if (IsExpired(now))
        {
            Status = PlatformAccessTicketStatus.Expired;
        }
    }
}
