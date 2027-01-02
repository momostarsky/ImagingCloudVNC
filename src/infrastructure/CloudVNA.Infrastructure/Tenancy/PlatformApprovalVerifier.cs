using CloudVNA.Modules.Tenancy.Application.Platform;

namespace CloudVNA.Infrastructure.Tenancy;

/// <summary>将审批工单服务适配为平台上下文解析器所需的 <see cref="IPlatformApprovalVerifier"/>。</summary>
public sealed class PlatformApprovalVerifier : IPlatformApprovalVerifier
{
    private readonly PlatformAccessTicketService _service;

    public PlatformApprovalVerifier(PlatformAccessTicketService service)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
    }

    public Task<bool> IsApprovedAsync(PlatformApprovalRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _service.VerifyAsync(
            new PlatformAccessVerificationRequest(
                request.TargetTenantId,
                request.OperatorUserId,
                request.ApprovalTicketId,
                request.ApproverUserId,
                request.ReasonCode,
                request.Permissions),
            cancellationToken);
    }
}
