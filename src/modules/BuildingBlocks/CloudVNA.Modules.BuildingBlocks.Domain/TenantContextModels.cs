using System.Collections.Frozen;

namespace CloudVNA.Modules.BuildingBlocks.Domain;

internal static class TenantContextValidation
{
    internal static void RequireNonEmpty(Guid value, string name)
    {
        if (value == Guid.Empty) throw new ArgumentException($"{name} 不得为空 Guid。", name);
    }

    internal static void RequireOptionalNonEmpty(Guid? value, string name)
    {
        if (value.HasValue)
        {
            RequireNonEmpty(value.Value, name);
        }
    }

    internal static string RequireText(string value, string name) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException($"{name} 不得为空。", name)
            : value;

    internal static IReadOnlySet<string> FreezePermissions(IEnumerable<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var permission in permissions)
        {
            if (string.IsNullOrWhiteSpace(permission))
            {
                throw new ArgumentException("权限点标识不得为空。", nameof(permissions));
            }

            set.Add(permission);
        }

        return set.ToFrozenSet(StringComparer.Ordinal);
    }

    internal static string NormalizeCertificateSha256(string value)
    {
        var text = RequireText(value, nameof(value));
        if (text.Length != 64 || !text.All(char.IsAsciiHexDigit))
        {
            throw new ArgumentException("CertificateSha256 必须为 64 位十六进制 SHA-256 指纹。", nameof(value));
        }

        return text.ToLowerInvariant();
    }
}

/// <summary>用户上下文：TenantId/UserId/MembershipId 均必须非空，GatewayId 可选。</summary>
public sealed record UserTenantContext : IUserTenantContext
{
    public UserTenantContext(
        Guid tenantId,
        Guid userId,
        Guid membershipId,
        IEnumerable<string> permissions,
        Guid? gatewayId = null)
    {
        TenantContextValidation.RequireNonEmpty(tenantId, nameof(tenantId));
        TenantContextValidation.RequireNonEmpty(userId, nameof(userId));
        TenantContextValidation.RequireNonEmpty(membershipId, nameof(membershipId));
        TenantContextValidation.RequireOptionalNonEmpty(gatewayId, nameof(gatewayId));
        TenantId = tenantId;
        UserId = userId;
        MembershipId = membershipId;
        Permissions = TenantContextValidation.FreezePermissions(permissions);
        GatewayId = gatewayId;
    }

    public Guid TenantId { get; }

    public Guid UserId { get; }

    public Guid MembershipId { get; }

    public Guid? GatewayId { get; }

    public IReadOnlySet<string> Permissions { get; }

    public TenantContextKind Kind => TenantContextKind.User;

    public string PrincipalType => TenantPrincipalTypes.User;
}

/// <summary>Gateway 机器主体上下文：TenantId/GatewayId/CredentialId 非空且证书指纹必须为合法 SHA-256。</summary>
public sealed record GatewayTenantContext : ISystemTenantContext
{
    public GatewayTenantContext(
        Guid tenantId,
        Guid gatewayId,
        Guid credentialId,
        string certificateSha256,
        IEnumerable<string> permissions)
    {
        TenantContextValidation.RequireNonEmpty(tenantId, nameof(tenantId));
        TenantContextValidation.RequireNonEmpty(gatewayId, nameof(gatewayId));
        TenantContextValidation.RequireNonEmpty(credentialId, nameof(credentialId));
        TenantId = tenantId;
        GatewayId = gatewayId;
        CredentialId = credentialId;
        CertificateSha256 = TenantContextValidation.NormalizeCertificateSha256(certificateSha256);
        Permissions = TenantContextValidation.FreezePermissions(permissions);
    }

    public Guid TenantId { get; }

    public Guid GatewayId { get; }

    public Guid CredentialId { get; }

    public string CertificateSha256 { get; }

    public IReadOnlySet<string> Permissions { get; }

    /// <summary>机器主体不伪造用户身份，恒为 null。</summary>
    public Guid? UserId => null;

    public TenantContextKind Kind => TenantContextKind.System;

    public string PrincipalType => TenantPrincipalTypes.Gateway;
}

/// <summary>Worker 系统任务上下文：仅强制 TenantId 非空，任务/来源事件/关联 Gateway 均可选且非空校验。</summary>
public sealed record SystemJobTenantContext : ISystemTenantContext
{
    public SystemJobTenantContext(
        Guid tenantId,
        Guid? jobId = null,
        Guid? sourceEventId = null,
        Guid? gatewayId = null,
        IEnumerable<string>? permissions = null)
    {
        TenantContextValidation.RequireNonEmpty(tenantId, nameof(tenantId));
        TenantContextValidation.RequireOptionalNonEmpty(jobId, nameof(jobId));
        TenantContextValidation.RequireOptionalNonEmpty(sourceEventId, nameof(sourceEventId));
        TenantContextValidation.RequireOptionalNonEmpty(gatewayId, nameof(gatewayId));
        TenantId = tenantId;
        JobId = jobId;
        SourceEventId = sourceEventId;
        GatewayId = gatewayId;
        Permissions = permissions is null
            ? FrozenSet<string>.Empty
            : TenantContextValidation.FreezePermissions(permissions);
    }

    public Guid TenantId { get; }

    public Guid? JobId { get; }

    public Guid? SourceEventId { get; }

    public Guid? GatewayId { get; }

    public IReadOnlySet<string> Permissions { get; }

    /// <summary>系统任务不伪造用户登录，恒为 null。</summary>
    public Guid? UserId => null;

    public TenantContextKind Kind => TenantContextKind.System;

    public string PrincipalType => TenantPrincipalTypes.SystemJob;
}

/// <summary>平台受控运维上下文：必须带审批工单与原因码，禁止自审批（ApproverUserId 不得等于 OperatorUserId）。</summary>
public sealed record PlatformTenantContext : IPlatformTenantContext
{
    public PlatformTenantContext(
        Guid tenantId,
        Guid operatorUserId,
        string approvalTicketId,
        string reasonCode,
        IEnumerable<string> permissions,
        Guid? approverUserId = null)
    {
        TenantContextValidation.RequireNonEmpty(tenantId, nameof(tenantId));
        TenantContextValidation.RequireNonEmpty(operatorUserId, nameof(operatorUserId));
        TenantContextValidation.RequireOptionalNonEmpty(approverUserId, nameof(approverUserId));
        if (approverUserId == operatorUserId)
        {
            throw new ArgumentException("ApproverUserId 不得与 OperatorUserId 相同（禁止自审批）。", nameof(approverUserId));
        }

        TenantId = tenantId;
        OperatorUserId = operatorUserId;
        ApprovalTicketId = TenantContextValidation.RequireText(approvalTicketId, nameof(approvalTicketId));
        ReasonCode = TenantContextValidation.RequireText(reasonCode, nameof(reasonCode));
        ApproverUserId = approverUserId;
        Permissions = TenantContextValidation.FreezePermissions(permissions);
    }

    public Guid TenantId { get; }

    public Guid OperatorUserId { get; }

    public string ApprovalTicketId { get; }

    public string ReasonCode { get; }

    public Guid? ApproverUserId { get; }

    public IReadOnlySet<string> Permissions { get; }

    public TenantContextKind Kind => TenantContextKind.Platform;

    public string PrincipalType => TenantPrincipalTypes.Platform;
}
