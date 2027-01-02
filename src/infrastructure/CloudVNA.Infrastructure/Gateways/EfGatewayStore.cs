using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Modules.Gateways.Application;
using CloudVNA.Modules.Gateways.Domain;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Gateways;

/// <summary>EF Core Gateway 持久化适配；租户过滤由 DbContext 全局过滤器与 PostgreSQL RLS 双重保证。</summary>
public sealed class EfGatewayStore : IGatewayStore
{
    private readonly CloudVnaDbContext _context;

    public EfGatewayStore(CloudVnaDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task<Gateway?> FindAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default) =>
        await _context.Gateways
            .SingleOrDefaultAsync(g => g.TenantId == tenantId && g.Id == gatewayId, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Gateway>> ListAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        await _context.Gateways
            .Where(g => g.TenantId == tenantId)
            .OrderBy(g => g.RegisteredAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddAsync(Gateway gateway, CancellationToken cancellationToken = default)
    {
        _context.Gateways.Add(gateway);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(Gateway gateway, CancellationToken cancellationToken = default)
    {
        _context.Gateways.Update(gateway);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CallingAeBinding?> FindBindingByAeAsync(Guid tenantId, string callingAeTitle, CancellationToken cancellationToken = default)
    {
        var normalized = callingAeTitle.Trim().ToUpperInvariant();
        return await _context.CallingAeBindings
            .SingleOrDefaultAsync(b => b.TenantId == tenantId && b.CallingAeTitle == normalized, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<CallingAeBinding>> ListBindingsAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
        await _context.CallingAeBindings
            .Where(b => b.TenantId == tenantId)
            .OrderBy(b => b.BoundAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task AddBindingAsync(CallingAeBinding binding, CancellationToken cancellationToken = default)
    {
        _context.CallingAeBindings.Add(binding);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<GatewayCallbackProfile?> FindCallbackProfileAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default) =>
        await _context.GatewayCallbackProfiles
            .SingleOrDefaultAsync(p => p.TenantId == tenantId && p.GatewayId == gatewayId, cancellationToken)
            .ConfigureAwait(false);

    public async Task AddCallbackProfileAsync(GatewayCallbackProfile profile, CancellationToken cancellationToken = default)
    {
        _context.GatewayCallbackProfiles.Add(profile);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveCallbackProfileAsync(GatewayCallbackProfile profile, CancellationToken cancellationToken = default)
    {
        _context.GatewayCallbackProfiles.Update(profile);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
