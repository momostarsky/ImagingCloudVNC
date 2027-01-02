namespace CloudVNA.Modules.Identity.Application.Identity;

/// <summary>已持久化的用户成员关系快照；TenantId 仅来自服务端 Membership，不来自客户端参数。</summary>
public sealed record IdentityMembership(
    Guid TenantId,
    Guid MembershipId,
    Guid UserId,
    bool IsActive,
    IReadOnlyList<string> RoleCodes);

/// <summary>认证/上下文解析失败分类；异常消息仅含稳定错误码与说明，绝不包含令牌明文或声明原文。</summary>
public sealed class IdentityAuthenticationException : InvalidOperationException
{
    public IdentityAuthenticationException(string code, string message)
        : base($"{code}: {message}")
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>不可信的客户端请求参数；仅用于与已认证 Membership 核对，不能作为租户授权依据。</summary>
public sealed record UntrustedRequestParameters(
    string? HeaderTenantId = null,
    string? QueryTenantId = null,
    string? BodyTenantId = null,
    string? BodyMembershipId = null);

public interface IIdentityMembershipDirectory
{
    Task<IReadOnlyCollection<IdentityMembership>> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
}

public interface IAuthenticationEventSink
{
    void Record(AuthenticationEvent authenticationEvent);
}

/// <summary>认证事件仅记录用户/租户/结果码，绝不记录令牌或密钥材料。</summary>
public sealed record AuthenticationEvent(
    DateTimeOffset OccurredAt,
    string Outcome,
    string ReasonCode,
    Guid? UserId,
    Guid? TenantId,
    Guid? MembershipId);

public sealed class InMemoryAuthenticationEventSink : IAuthenticationEventSink
{
    private readonly List<AuthenticationEvent> _events = [];
    private readonly object _gate = new();

    public IReadOnlyList<AuthenticationEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return _events.ToList();
            }
        }
    }

    public void Record(AuthenticationEvent authenticationEvent)
    {
        ArgumentNullException.ThrowIfNull(authenticationEvent);
        lock (_gate)
        {
            _events.Add(authenticationEvent);
        }
    }
}
