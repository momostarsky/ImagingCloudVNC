using CloudVNA.Modules.Gateways.Domain;

namespace CloudVNA.Modules.Gateways.Application;

public interface IGatewayStore
{
    Task<Gateway?> FindAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Gateway>> ListAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task AddAsync(Gateway gateway, CancellationToken cancellationToken = default);

    Task SaveAsync(Gateway gateway, CancellationToken cancellationToken = default);

    Task<CallingAeBinding?> FindBindingByAeAsync(Guid tenantId, string callingAeTitle, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CallingAeBinding>> ListBindingsAsync(Guid tenantId, CancellationToken cancellationToken = default);

    Task AddBindingAsync(CallingAeBinding binding, CancellationToken cancellationToken = default);

    Task<GatewayCallbackProfile?> FindCallbackProfileAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default);

    Task AddCallbackProfileAsync(GatewayCallbackProfile profile, CancellationToken cancellationToken = default);

    Task SaveCallbackProfileAsync(GatewayCallbackProfile profile, CancellationToken cancellationToken = default);
}

/// <summary>应用层内存存储（单元测试/本地等价运行）；生产由 CloudVNA.Infrastructure 的 EF 实现替换。</summary>
public sealed class InMemoryGatewayStore : IGatewayStore
{
    private readonly Dictionary<(Guid TenantId, Guid Id), Gateway> _gateways = [];
    private readonly Dictionary<(Guid TenantId, Guid Id), CallingAeBinding> _bindings = [];
    private readonly Dictionary<(Guid TenantId, Guid GatewayId), GatewayCallbackProfile> _profiles = [];
    private readonly object _gate = new();

    public Task<Gateway?> FindAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _gateways.TryGetValue((tenantId, gatewayId), out var gateway);
            return Task.FromResult(gateway);
        }
    }

    public Task<IReadOnlyList<Gateway>> ListAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<Gateway>>(
                _gateways.Values.Where(g => g.TenantId == tenantId).OrderBy(g => g.RegisteredAt).ToList());
        }
    }

    public Task AddAsync(Gateway gateway, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_gateways.TryAdd((gateway.TenantId, gateway.Id), gateway))
                throw new InvalidOperationException("Gateway 已存在。");
        }

        return Task.CompletedTask;
    }

    public Task SaveAsync(Gateway gateway, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_gateways.ContainsKey((gateway.TenantId, gateway.Id)))
                throw new InvalidOperationException("Gateway 不存在。");
            _gateways[(gateway.TenantId, gateway.Id)] = gateway;
        }

        return Task.CompletedTask;
    }

    public Task<CallingAeBinding?> FindBindingByAeAsync(Guid tenantId, string callingAeTitle, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var normalized = callingAeTitle.Trim().ToUpperInvariant();
            var match = _bindings.Values.FirstOrDefault(b =>
                b.TenantId == tenantId && string.Equals(b.CallingAeTitle, normalized, StringComparison.Ordinal));
            return Task.FromResult(match);
        }
    }

    public Task<IReadOnlyList<CallingAeBinding>> ListBindingsAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<CallingAeBinding>>(
                _bindings.Values.Where(b => b.TenantId == tenantId).OrderBy(b => b.BoundAt).ToList());
        }
    }

    public Task AddBindingAsync(CallingAeBinding binding, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_bindings.TryAdd((binding.TenantId, binding.Id), binding))
                throw new InvalidOperationException("CallingAeBinding 已存在。");
        }

        return Task.CompletedTask;
    }

    public Task<GatewayCallbackProfile?> FindCallbackProfileAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _profiles.TryGetValue((tenantId, gatewayId), out var profile);
            return Task.FromResult(profile);
        }
    }

    public Task AddCallbackProfileAsync(GatewayCallbackProfile profile, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_profiles.TryAdd((profile.TenantId, profile.GatewayId), profile))
                throw new InvalidOperationException("GatewayCallbackProfile 已存在。");
        }

        return Task.CompletedTask;
    }

    public Task SaveCallbackProfileAsync(GatewayCallbackProfile profile, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_profiles.ContainsKey((profile.TenantId, profile.GatewayId)))
                throw new InvalidOperationException("GatewayCallbackProfile 不存在。");
            _profiles[(profile.TenantId, profile.GatewayId)] = profile;
        }

        return Task.CompletedTask;
    }
}
