using System.Collections.Frozen;

namespace CloudVNA.Modules.Identity.Application.Caching;

public sealed record MembershipPermissionKey(Guid TenantId, Guid UserId, Guid MembershipId);

public sealed record MembershipChangedEvent(
    Guid TenantId,
    Guid UserId,
    Guid MembershipId,
    bool IsActive,
    IReadOnlyList<string> RoleCodes,
    DateTimeOffset OccurredAt);

public interface IPermissionCacheInvalidationBus
{
    void Publish(MembershipChangedEvent change);
}

/// <summary>主动失效总线的最小内存实现；可模拟通知丢失以验证 TTL 兜底路径。</summary>
public sealed class InMemoryPermissionCacheInvalidationBus : IPermissionCacheInvalidationBus
{
    private readonly List<Action<MembershipChangedEvent>> _subscribers = [];
    private readonly object _gate = new();

    public bool DeliveryEnabled { get; set; } = true;

    public int PublishedCount { get; private set; }

    public IDisposable Subscribe(Action<MembershipChangedEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        lock (_gate)
        {
            _subscribers.Add(handler);
        }

        return new Subscription(this, handler);
    }

    public void Publish(MembershipChangedEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);
        PublishedCount++;
        if (!DeliveryEnabled) return;
        Action<MembershipChangedEvent>[] snapshot;
        lock (_gate)
        {
            snapshot = _subscribers.ToArray();
        }

        foreach (var subscriber in snapshot)
        {
            subscriber(change);
        }
    }

    private void Unsubscribe(Action<MembershipChangedEvent> handler)
    {
        lock (_gate)
        {
            _subscribers.Remove(handler);
        }
    }

    private sealed class Subscription(InMemoryPermissionCacheInvalidationBus owner, Action<MembershipChangedEvent> handler) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner.Unsubscribe(handler);
        }
    }
}

/// <summary>
/// 权限缓存：硬上限 TTL ≤ 30s，主动失效事件到达时立即移除条目（收敛目标 ≤5s）；
/// 主动通道丢失时由 TTL 兜底收敛。缓存值按 Membership 版本校验，防止陈旧角色权限被复用。
/// </summary>
public sealed class PermissionCache : IDisposable
{
    public static readonly TimeSpan MaxAllowedTtl = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan ActiveInvalidationSla = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<MembershipPermissionKey, Entry> _entries = [];
    private readonly Dictionary<Guid, long> _membershipVersions = [];
    private readonly object _gate = new();
    private readonly IDisposable? _subscription;

    public PermissionCache(
        TimeProvider? timeProvider = null,
        TimeSpan? ttl = null,
        IPermissionCacheInvalidationBus? invalidationBus = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        Ttl = ttl ?? TimeSpan.FromSeconds(30);
        if (Ttl <= TimeSpan.Zero || Ttl > MaxAllowedTtl)
            throw new ArgumentOutOfRangeException(nameof(ttl), "权限缓存 TTL 必须大于 0 且不超过 30 秒硬上限。");
        if (invalidationBus is not null)
        {
            _subscription = (invalidationBus as InMemoryPermissionCacheInvalidationBus)?.Subscribe(Invalidate);
        }
    }

    public TimeSpan Ttl { get; }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    public void Set(MembershipPermissionKey key, IEnumerable<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            var version = _membershipVersions.GetValueOrDefault(key.MembershipId, 0);
            _entries[key] = new Entry(permissions.ToFrozenSet(StringComparer.Ordinal), now + Ttl, version);
        }
    }

    public IReadOnlySet<string>? TryGet(MembershipPermissionKey key)
    {
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var entry))
            {
                return null;
            }

            if (entry.ExpiresAt <= now || entry.MembershipVersion != _membershipVersions.GetValueOrDefault(key.MembershipId, 0))
            {
                _entries.Remove(key);
                return null;
            }

            return entry.Permissions;
        }
    }

    public void Invalidate(MembershipChangedEvent change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_gate)
        {
            _membershipVersions[change.MembershipId] = _membershipVersions.GetValueOrDefault(change.MembershipId, 0) + 1;
            var keys = _entries.Keys
                .Where(key => key.MembershipId == change.MembershipId
                    || (key.TenantId == change.TenantId && key.UserId == change.UserId))
                .ToList();
            foreach (var key in keys)
            {
                _entries.Remove(key);
            }
        }
    }

    public void InvalidateKey(MembershipPermissionKey key)
    {
        lock (_gate)
        {
            _entries.Remove(key);
        }
    }

    public void Dispose() => _subscription?.Dispose();

    private sealed record Entry(IReadOnlySet<string> Permissions, DateTimeOffset ExpiresAt, long MembershipVersion);
}

/// <summary>成员/角色变更权限缓存服务：更新角色/状态时主动失效并返回新权限；支持主动通道失效后的 TTL 兜底。</summary>
public sealed class MembershipPermissionService
{
    private readonly PermissionCache _cache;
    private readonly IPermissionCacheInvalidationBus _bus;
    private readonly TimeProvider _timeProvider;
    private readonly Func<bool, IEnumerable<string>, IReadOnlySet<string>> _permissionResolver;
    private readonly Dictionary<Guid, MembershipState> _states = [];
    private readonly object _gate = new();

    public MembershipPermissionService(
        PermissionCache cache,
        IPermissionCacheInvalidationBus bus,
        Func<bool, IEnumerable<string>, IReadOnlySet<string>> permissionResolver,
        TimeProvider? timeProvider = null)
    {
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _permissionResolver = permissionResolver ?? throw new ArgumentNullException(nameof(permissionResolver));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public void Register(MembershipPermissionKey key, bool isActive, IReadOnlyList<string> roleCodes)
    {
        ArgumentNullException.ThrowIfNull(roleCodes);
        lock (_gate)
        {
            _states[key.MembershipId] = new MembershipState(key, isActive, roleCodes.ToArray());
        }
    }

    public void ApplyChange(MembershipPermissionKey key, bool isActive, IReadOnlyList<string> roleCodes)
    {
        ArgumentNullException.ThrowIfNull(roleCodes);
        lock (_gate)
        {
            _states[key.MembershipId] = new MembershipState(key, isActive, roleCodes.ToArray());
        }

        var change = new MembershipChangedEvent(
            key.TenantId, key.UserId, key.MembershipId, isActive, roleCodes.ToArray(), _timeProvider.GetUtcNow());
        _bus.Publish(change);
    }

    public IReadOnlySet<string> GetPermissions(MembershipPermissionKey key)
    {
        var cached = _cache.TryGet(key);
        if (cached is not null)
        {
            return cached;
        }

        MembershipState state;
        lock (_gate)
        {
            if (!_states.TryGetValue(key.MembershipId, out state!))
            {
                return FrozenSet<string>.Empty;
            }
        }

        var permissions = _permissionResolver(state.IsActive, state.RoleCodes);
        _cache.Set(key, permissions);
        return permissions;
    }

    private sealed record MembershipState(MembershipPermissionKey Key, bool IsActive, IReadOnlyList<string> RoleCodes);
}
