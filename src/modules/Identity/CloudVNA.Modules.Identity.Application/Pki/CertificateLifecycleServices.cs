using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Identity.Domain;

namespace CloudVNA.Modules.Identity.Application.Pki;

public sealed class CertificateLifecycleAuthorizationException : UnauthorizedAccessException
{
    public CertificateLifecycleAuthorizationException(string permissionCode)
        : base($"缺少所需权限：{permissionCode}")
    {
        PermissionCode = permissionCode;
    }

    public string PermissionCode { get; }

    public int StatusCode => 403;
}

public sealed class CertificateRecoverySelfApprovalException : InvalidOperationException
{
    public CertificateRecoverySelfApprovalException()
        : base("申请人不得自批证书恢复申请。")
    {
    }

    public int StatusCode => 403;
}

/// <summary>证书轮换：旧证书保留受控重叠窗口，新证书替代旧证书并需激活；旧凭证历史保留。</summary>
public sealed class CertificateRotationService
{
    public const string RotatePermission = "certificate.rotate";

    private readonly CsrValidator _validator;
    private readonly IMachineCertificateAuthority _authority;
    private readonly ICertificateCredentialStore _store;
    private readonly TimeProvider _timeProvider;

    public CertificateRotationService(
        CsrValidator validator,
        IMachineCertificateAuthority authority,
        ICertificateCredentialStore store,
        TimeProvider? timeProvider = null)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _authority = authority ?? throw new ArgumentNullException(nameof(authority));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<IssuedCertificateCredential> RotateAsync(
        ITenantContext context,
        Guid oldCredentialId,
        byte[] csrDer,
        TimeSpan? overlap = null,
        TimeSpan? newValidity = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(RotatePermission))
            throw new CertificateLifecycleAuthorizationException(RotatePermission);
        if (context.TenantId == Guid.Empty)
            throw new InvalidOperationException("缺少有效租户上下文。");
        var old = await _store.FindAsync(context.TenantId, oldCredentialId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("旧证书凭证不存在或不属于当前租户。");
        if (old.Status != CertificateStatus.Active)
            throw new InvalidOperationException("只有 Active 证书可以轮换。");

        var now = _timeProvider.GetUtcNow();
        var overlapWindow = overlap ?? TimeSpan.FromDays(7);
        if (overlapWindow < TimeSpan.Zero || overlapWindow > TimeSpan.FromDays(30))
            throw new ArgumentOutOfRangeException(nameof(overlap), "重叠窗口必须在 0-30 天之间。");
        var validated = _validator.Validate(csrDer, old.GatewayId);
        var issued = await _authority.SignAsync(validated, now, newValidity ?? TimeSpan.FromDays(90), cancellationToken)
            .ConfigureAwait(false);
        var overlapEnd = now.Add(overlapWindow);
        if (overlapEnd > old.NotAfter) overlapEnd = old.NotAfter;
        if (overlapEnd < now) overlapEnd = now;
        old.SetOverlapUntil(overlapEnd);
        await _store.SaveAsync(old, cancellationToken).ConfigureAwait(false);

        var newCredential = new CertificateCredential(
            context.TenantId,
            Guid.NewGuid(),
            old.GatewayId,
            issued.LeafCertificateDer,
            now,
            supersedesCredentialId: old.Id);
        await _store.AddAsync(newCredential, cancellationToken).ConfigureAwait(false);
        return new IssuedCertificateCredential(newCredential, issued.ChainDer);
    }
}

public interface ICertificateRecoveryRequestStore
{
    Task AddAsync(CertificateRecoveryRequest request, CancellationToken cancellationToken = default);

    Task<CertificateRecoveryRequest?> FindAsync(Guid tenantId, Guid requestId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CertificateRecoveryRequest>> ListByCredentialAsync(Guid tenantId, Guid credentialId, CancellationToken cancellationToken = default);

    Task SaveAsync(CertificateRecoveryRequest request, CancellationToken cancellationToken = default);
}

public sealed class InMemoryCertificateRecoveryRequestStore : ICertificateRecoveryRequestStore
{
    private readonly Dictionary<(Guid TenantId, Guid Id), CertificateRecoveryRequest> _requests = [];
    private readonly object _gate = new();

    public Task AddAsync(CertificateRecoveryRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_requests.TryAdd((request.TenantId, request.Id), request))
                throw new InvalidOperationException("恢复申请已存在。");
        }

        return Task.CompletedTask;
    }

    public Task<CertificateRecoveryRequest?> FindAsync(Guid tenantId, Guid requestId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _requests.TryGetValue((tenantId, requestId), out var request);
            return Task.FromResult(request);
        }
    }

    public Task<IReadOnlyList<CertificateRecoveryRequest>> ListByCredentialAsync(Guid tenantId, Guid credentialId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<CertificateRecoveryRequest>>(
                _requests.Values.Where(r => r.TenantId == tenantId && r.CredentialId == credentialId)
                    .OrderBy(r => r.RequestedAt).ToList());
        }
    }

    public Task SaveAsync(CertificateRecoveryRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_requests.ContainsKey((request.TenantId, request.Id)))
                throw new InvalidOperationException("恢复申请不存在。");
            _requests[(request.TenantId, request.Id)] = request;
        }

        return Task.CompletedTask;
    }
}

/// <summary>证书过期恢复/续期审批：未授权拒绝、申请人不得自批、批准后重新签发新证书并保留旧历史。</summary>
public sealed class CertificateRecoveryService
{
    public const string RequestPermission = "certificate.rotate";
    public const string ApprovePermission = "certificate.issue";
    public const string ReadPermission = "certificate.read";

    private readonly ICertificateCredentialStore _credentialStore;
    private readonly ICertificateRecoveryRequestStore _requestStore;
    private readonly CsrValidator _validator;
    private readonly IMachineCertificateAuthority _authority;
    private readonly TimeProvider _timeProvider;

    public CertificateRecoveryService(
        ICertificateCredentialStore credentialStore,
        ICertificateRecoveryRequestStore requestStore,
        CsrValidator validator,
        IMachineCertificateAuthority authority,
        TimeProvider? timeProvider = null)
    {
        _credentialStore = credentialStore ?? throw new ArgumentNullException(nameof(credentialStore));
        _requestStore = requestStore ?? throw new ArgumentNullException(nameof(requestStore));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _authority = authority ?? throw new ArgumentNullException(nameof(authority));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<CertificateRecoveryRequest> RequestRecoveryAsync(
        ITenantContext context,
        Guid credentialId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(RequestPermission))
            throw new CertificateLifecycleAuthorizationException(RequestPermission);
        if (context.TenantId == Guid.Empty)
            throw new InvalidOperationException("缺少有效租户上下文。");
        var credential = await _credentialStore.FindAsync(context.TenantId, credentialId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("证书凭证不存在或不属于当前租户。");
        var now = _timeProvider.GetUtcNow();
        if (!credential.IsExpired(now))
            throw new InvalidOperationException("仅已过期证书可以发起过期恢复申请。");
        var request = new CertificateRecoveryRequest(
            context.TenantId,
            Guid.NewGuid(),
            credential.GatewayId,
            credential.Id,
            TenantContextMembership.MembershipIdOf(context),
            reason,
            now);
        await _requestStore.AddAsync(request, cancellationToken).ConfigureAwait(false);
        return request;
    }

    public async Task<IssuedCertificateCredential> ApproveAsync(
        ITenantContext context,
        Guid requestId,
        byte[] csrDer,
        TimeSpan? newValidity = null,
        string? decisionReason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(ApprovePermission))
            throw new CertificateLifecycleAuthorizationException(ApprovePermission);
        var request = await _requestStore.FindAsync(context.TenantId, requestId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("恢复申请不存在或不属于当前租户。");
        if (request.Status != CertificateRecoveryStatus.Pending)
            throw new InvalidOperationException("恢复申请已处理。");
        if (request.RequestedBy == TenantContextMembership.MembershipIdOf(context))
            throw new CertificateRecoverySelfApprovalException();
        var oldCredential = await _credentialStore.FindAsync(context.TenantId, request.CredentialId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("原证书凭证不存在。");
        var now = _timeProvider.GetUtcNow();
        var validated = _validator.Validate(csrDer, oldCredential.GatewayId);
        var issued = await _authority.SignAsync(validated, now, newValidity ?? TimeSpan.FromDays(90), cancellationToken)
            .ConfigureAwait(false);
        var newCredential = new CertificateCredential(
            context.TenantId,
            Guid.NewGuid(),
            oldCredential.GatewayId,
            issued.LeafCertificateDer,
            now,
            supersedesCredentialId: oldCredential.Id);
        await _credentialStore.AddAsync(newCredential, cancellationToken).ConfigureAwait(false);
        if (oldCredential.Status is CertificateStatus.Active or CertificateStatus.PendingActivation)
        {
            oldCredential.MarkSuperseded(now);
            await _credentialStore.SaveAsync(oldCredential, cancellationToken).ConfigureAwait(false);
        }

        request.Approve(TenantContextMembership.MembershipIdOf(context), now, newCredential.Id, decisionReason);
        await _requestStore.SaveAsync(request, cancellationToken).ConfigureAwait(false);
        return new IssuedCertificateCredential(newCredential, issued.ChainDer);
    }

    public async Task<CertificateRecoveryRequest> RejectAsync(
        ITenantContext context,
        Guid requestId,
        string? decisionReason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(ApprovePermission))
            throw new CertificateLifecycleAuthorizationException(ApprovePermission);
        var request = await _requestStore.FindAsync(context.TenantId, requestId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("恢复申请不存在或不属于当前租户。");
        if (request.Status != CertificateRecoveryStatus.Pending)
            throw new InvalidOperationException("恢复申请已处理。");
        if (request.RequestedBy == TenantContextMembership.MembershipIdOf(context))
            throw new CertificateRecoverySelfApprovalException();
        request.Reject(TenantContextMembership.MembershipIdOf(context), _timeProvider.GetUtcNow(), decisionReason);
        await _requestStore.SaveAsync(request, cancellationToken).ConfigureAwait(false);
        return request;
    }

    public async Task<IReadOnlyList<CertificateRecoveryRequest>> ListAsync(
        ITenantContext context,
        Guid credentialId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(ReadPermission))
            throw new CertificateLifecycleAuthorizationException(ReadPermission);
        return await _requestStore.ListByCredentialAsync(context.TenantId, credentialId, cancellationToken).ConfigureAwait(false);
    }
}

public sealed record ManagedConnection(Guid ConnectionId, Guid TenantId, Guid GatewayId, Guid CredentialId, Action Abort);

/// <summary>受管连接注册表：吊销时仅断开目标凭证连接，不影响其他凭证/租户连接。</summary>
public sealed class InMemoryConnectionRegistry
{
    private readonly Dictionary<Guid, ManagedConnection> _connections = [];
    private readonly List<(Guid ConnectionId, Guid CredentialId, DateTimeOffset DisconnectedAt)> _aborted = [];
    private readonly object _gate = new();

    public int ActiveCount
    {
        get
        {
            lock (_gate)
            {
                return _connections.Count;
            }
        }
    }

    public IReadOnlyList<(Guid ConnectionId, Guid CredentialId, DateTimeOffset DisconnectedAt)> Aborted
    {
        get
        {
            lock (_gate)
            {
                return _aborted.ToList();
            }
        }
    }

    public void Register(ManagedConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        lock (_gate)
        {
            _connections[connection.ConnectionId] = connection;
        }
    }

    public void Unregister(Guid connectionId)
    {
        lock (_gate)
        {
            _connections.Remove(connectionId);
        }
    }

    public int DisconnectByCredential(Guid tenantId, Guid credentialId, DateTimeOffset now)
    {
        List<ManagedConnection> targets;
        lock (_gate)
        {
            targets = _connections.Values
                .Where(c => c.TenantId == tenantId && c.CredentialId == credentialId)
                .ToList();
            foreach (var target in targets)
            {
                _connections.Remove(target.ConnectionId);
                _aborted.Add((target.ConnectionId, target.CredentialId, now));
            }
        }

        foreach (var target in targets)
        {
            target.Abort();
        }

        return targets.Count;
    }

    public int DisconnectByGateway(Guid tenantId, Guid gatewayId, DateTimeOffset now)
    {
        List<ManagedConnection> targets;
        lock (_gate)
        {
            targets = _connections.Values
                .Where(c => c.TenantId == tenantId && c.GatewayId == gatewayId)
                .ToList();
            foreach (var target in targets)
            {
                _connections.Remove(target.ConnectionId);
                _aborted.Add((target.ConnectionId, target.CredentialId, now));
            }
        }

        foreach (var target in targets)
        {
            target.Abort();
        }

        return targets.Count;
    }
}

/// <summary>
/// 证书状态缓存：硬上限 TTL ≤30s，吊销时主动失效（目标 ≤5s 新连接拒绝）；
/// 主动失效通知丢失时由 TTL 兜底收敛。缓存仅加速拒绝，最终状态以凭证存储为准。
/// </summary>
public sealed class CertificateStatusCache
{
    public static readonly TimeSpan MaxAllowedTtl = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan ActiveInvalidationSla = TimeSpan.FromSeconds(5);

    private readonly Dictionary<Guid, Entry> _entries = [];
    private readonly TimeProvider _timeProvider;
    private readonly object _gate = new();

    public CertificateStatusCache(TimeProvider? timeProvider = null, TimeSpan? ttl = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        Ttl = ttl ?? TimeSpan.FromSeconds(30);
        if (Ttl <= TimeSpan.Zero || Ttl > MaxAllowedTtl)
            throw new ArgumentOutOfRangeException(nameof(ttl), "证书状态缓存 TTL 必须大于 0 且不超过 30 秒硬上限。");
    }

    public TimeSpan Ttl { get; }

    /// <summary>可模拟主动失效通知丢失，以验证 TTL 兜底。</summary>
    public bool InvalidationEnabled { get; set; } = true;

    public void Set(Guid credentialId, bool usable, CertificateStatus status)
    {
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            _entries[credentialId] = new Entry(usable, status, now + Ttl);
        }
    }

    public bool TryGet(Guid credentialId, out bool usable, out CertificateStatus status)
    {
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_entries.TryGetValue(credentialId, out var entry) && entry.ExpiresAt > now)
            {
                usable = entry.Usable;
                status = entry.Status;
                return true;
            }

            _entries.Remove(credentialId);
            usable = false;
            status = CertificateStatus.PendingActivation;
            return false;
        }
    }

    public void Invalidate(Guid credentialId)
    {
        if (!InvalidationEnabled) return;
        lock (_gate)
        {
            _entries.Remove(credentialId);
        }
    }

    private sealed record Entry(bool Usable, CertificateStatus Status, DateTimeOffset ExpiresAt);
}

/// <summary>证书吊销服务：吊销凭证、立即断开受影响连接并记录吊销原因与时间。</summary>
public sealed class CertificateRevocationService
{
    public const string RevokePermission = "certificate.revoke";

    private readonly ICertificateCredentialStore _store;
    private readonly InMemoryConnectionRegistry _connectionRegistry;
    private readonly TimeProvider _timeProvider;
    private readonly CertificateStatusCache? _statusCache;

    public CertificateRevocationService(
        ICertificateCredentialStore store,
        InMemoryConnectionRegistry connectionRegistry,
        TimeProvider? timeProvider = null,
        CertificateStatusCache? statusCache = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _connectionRegistry = connectionRegistry ?? throw new ArgumentNullException(nameof(connectionRegistry));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _statusCache = statusCache;
    }

    public async Task<RevocationResult> RevokeAsync(
        ITenantContext context,
        Guid credentialId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(RevokePermission))
            throw new CertificateLifecycleAuthorizationException(RevokePermission);
        if (context.TenantId == Guid.Empty)
            throw new InvalidOperationException("缺少有效租户上下文。");
        var credential = await _store.FindAsync(context.TenantId, credentialId, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("证书凭证不存在或不属于当前租户。");
        var now = _timeProvider.GetUtcNow();
        credential.Revoke(now, reason);
        await _store.SaveAsync(credential, cancellationToken).ConfigureAwait(false);
        _statusCache?.Invalidate(credential.Id);
        var disconnected = _connectionRegistry.DisconnectByCredential(context.TenantId, credential.Id, now);
        return new RevocationResult(credential, disconnected, now);
    }
}

public sealed record RevocationResult(CertificateCredential Credential, int DisconnectedConnections, DateTimeOffset RevokedAt);

internal static class TenantContextMembership
{
    public static Guid MembershipIdOf(ITenantContext context) =>
        context is CloudVNA.Modules.BuildingBlocks.Domain.UserTenantContext user
            ? user.MembershipId
            : Guid.Empty;
}
