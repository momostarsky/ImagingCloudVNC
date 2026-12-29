using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Infrastructure.Tenancy;

/// <summary>当前请求/作业/平台运维的租户上下文访问器；缺失即 fail-closed。</summary>
public interface ITenantContextAccessor
{
    ITenantContext? Current { get; }
    ITenantContext RequireCurrent();
    IDisposable Push(ITenantContext context);
}

public sealed class TenantContextAccessor : ITenantContextAccessor
{
    private readonly AsyncLocal<ITenantContext?> _current = new();
    public ITenantContext? Current => _current.Value;
    public ITenantContext RequireCurrent() => TenantContextGuard.Require(_current.Value);

    public IDisposable Push(ITenantContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var previous = _current.Value;
        _current.Value = context;
        return new Scope(this, previous);
    }

    private sealed class Scope(TenantContextAccessor owner, ITenantContext? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            owner._current.Value = previous;
        }
    }
}
