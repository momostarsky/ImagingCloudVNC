using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Modules.Tenancy.Application.Platform;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Tenancy;

public sealed class EfPlatformAccessTicketStore : IPlatformAccessTicketStore
{
    private readonly CloudVnaDbContext _context;

    public EfPlatformAccessTicketStore(CloudVnaDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task AddAsync(PlatformAccessTicket ticket, CancellationToken cancellationToken = default)
    {
        _context.PlatformAccessTickets.Add(ticket);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<PlatformAccessTicket?> FindAsync(Guid tenantId, Guid ticketId, CancellationToken cancellationToken = default) =>
        await _context.PlatformAccessTickets
            .SingleOrDefaultAsync(ticket => ticket.TenantId == tenantId && ticket.Id == ticketId, cancellationToken)
            .ConfigureAwait(false);

    public async Task SaveAsync(PlatformAccessTicket ticket, CancellationToken cancellationToken = default)
    {
        _context.PlatformAccessTickets.Update(ticket);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
