namespace CloudVNA.Modules.BuildingBlocks.Domain;

/// <summary>租户上下文三大类别：用户、系统（机器/后台任务）、平台受控运维。</summary>
public enum TenantContextKind
{
    User,
    System,
    Platform,
}

/// <summary>审计用稳定主体类型标识；与 <see cref="ITenantContext.PrincipalType"/> 对应。</summary>
public static class TenantPrincipalTypes
{
    public const string User = "User";
    public const string Gateway = "Gateway";
    public const string SystemJob = "SystemJob";
    public const string Platform = "Platform";
}

/// <summary>已认证的租户上下文契约。所有实现必须满足 fail-closed：
/// <list type="bullet">
/// <item><description><see cref="TenantId"/> 必须非空，且只能来自服务端认证与归属校验结果，禁止信任 Header/Body/Query/URL 声明的 tenantId。</description></item>
/// <item><description><see cref="Permissions"/> 为不可变权限点快照；授权判定不得因集合为空而放行。</description></item>
/// <item><description>缺少上下文时禁止回退到空 Tenant、默认租户或 Platform；调用方必须经 <see cref="TenantContextGuard.Require"/> 拒绝执行。</description></item>
/// </list>
/// </summary>
public interface ITenantContext
{
    Guid TenantId { get; }

    TenantContextKind Kind { get; }

    string PrincipalType { get; }

    IReadOnlySet<string> Permissions { get; }
}

/// <summary>用户主体上下文：来自已认证用户及其 Active Membership，不得由机器主体伪造。</summary>
public interface IUserTenantContext : ITenantContext
{
    Guid UserId { get; }

    Guid MembershipId { get; }

    /// <summary>可选关联 GatewayId；用户上下文不得强制要求非空。</summary>
    Guid? GatewayId { get; }
}

/// <summary>
/// 系统主体上下文（Gateway mTLS 机器身份或 Worker 系统任务）：User 身份不存在且不得伪造。
/// 具体字段由 <see cref="GatewayTenantContext"/> 或 <see cref="SystemJobTenantContext"/> 提供。
/// </summary>
public interface ISystemTenantContext : ITenantContext
{
    /// <summary>系统主体不得伪造用户身份，实现恒为 null。</summary>
    Guid? UserId { get; }
}

/// <summary>
/// 平台受控跨租户运维上下文：仅专用运维服务在验证审批工单后构造，普通中间件永不自动构造；
/// 仍受单一目标租户 <see cref="ITenantContext.TenantId"/> 与 RLS/审计约束，不表示绕过隔离。
/// </summary>
public interface IPlatformTenantContext : ITenantContext
{
    Guid OperatorUserId { get; }

    string ApprovalTicketId { get; }

    /// <summary>需双人审批时必填，且不得与 <see cref="OperatorUserId"/> 相同。</summary>
    Guid? ApproverUserId { get; }

    string ReasonCode { get; }
}

/// <summary>无上下文访问 fail-closed 拒绝异常。</summary>
public sealed class TenantContextMissingException : InvalidOperationException
{
    public TenantContextMissingException()
        : base("缺少经过认证的租户上下文，已按 fail-closed 约定拒绝执行。")
    {
    }
}

/// <summary>无上下文访问统一守卫；访问租户数据或执行租户用例前必须调用。</summary>
public static class TenantContextGuard
{
    public static ITenantContext Require(ITenantContext? context) =>
        context ?? throw new TenantContextMissingException();
}
