using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Identity.Domain;

public enum CertificateRecoveryStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>证书过期恢复/续期审批记录：禁止直接延长旧证书有效期，须独立审批人批准后重新签发新凭证并保留历史。</summary>
public sealed class CertificateRecoveryRequest : TenantScopedEntity
{
    private CertificateRecoveryRequest()
    {
    }

    public CertificateRecoveryRequest(
        Guid tenantId,
        Guid id,
        Guid gatewayId,
        Guid credentialId,
        Guid requestedBy,
        string reason,
        DateTimeOffset requestedAt) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id 不能为空。", nameof(id));
        if (gatewayId == Guid.Empty) throw new ArgumentException("GatewayId 不能为空。", nameof(gatewayId));
        if (credentialId == Guid.Empty) throw new ArgumentException("CredentialId 不能为空。", nameof(credentialId));
        if (requestedBy == Guid.Empty) throw new ArgumentException("RequestedBy 不能为空。", nameof(requestedBy));
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 256)
            throw new ArgumentException("Reason 必须为 1-256 位非空字符串。", nameof(reason));
        Id = id;
        GatewayId = gatewayId;
        CredentialId = credentialId;
        RequestedBy = requestedBy;
        Reason = reason.Trim();
        RequestedAt = requestedAt;
        Status = CertificateRecoveryStatus.Pending;
    }

    public Guid Id { get; private set; }

    public Guid GatewayId { get; private set; }

    public Guid CredentialId { get; private set; }

    public CertificateRecoveryStatus Status { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    public Guid RequestedBy { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    public Guid? IssuedCredentialId { get; private set; }

    public string? DecisionReason { get; private set; }

    public void Approve(Guid approvedBy, DateTimeOffset now, Guid issuedCredentialId, string? decisionReason = null)
    {
        if (Status != CertificateRecoveryStatus.Pending)
            throw new InvalidOperationException("只有 Pending 恢复申请可以批准。");
        if (approvedBy == Guid.Empty)
            throw new ArgumentException("ApprovedBy 不能为空。", nameof(approvedBy));
        if (approvedBy == RequestedBy)
            throw new InvalidOperationException("申请人不得自批恢复申请。");
        if (issuedCredentialId == Guid.Empty)
            throw new ArgumentException("IssuedCredentialId 不能为空。", nameof(issuedCredentialId));
        if (decisionReason is { Length: > 256 })
            throw new ArgumentException("DecisionReason 不得超过 256 位。", nameof(decisionReason));
        Status = CertificateRecoveryStatus.Approved;
        ApprovedBy = approvedBy;
        ApprovedAt = now;
        IssuedCredentialId = issuedCredentialId;
        DecisionReason = decisionReason?.Trim();
    }

    public void Reject(Guid approvedBy, DateTimeOffset now, string? decisionReason = null)
    {
        if (Status != CertificateRecoveryStatus.Pending)
            throw new InvalidOperationException("只有 Pending 恢复申请可以拒绝。");
        if (approvedBy == Guid.Empty)
            throw new ArgumentException("ApprovedBy 不能为空。", nameof(approvedBy));
        if (approvedBy == RequestedBy)
            throw new InvalidOperationException("申请人不得自批恢复申请。");
        if (decisionReason is { Length: > 256 })
            throw new ArgumentException("DecisionReason 不得超过 256 位。", nameof(decisionReason));
        Status = CertificateRecoveryStatus.Rejected;
        ApprovedBy = approvedBy;
        ApprovedAt = now;
        DecisionReason = decisionReason?.Trim();
    }
}
