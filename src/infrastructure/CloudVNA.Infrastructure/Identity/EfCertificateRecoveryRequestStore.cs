using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Modules.Identity.Application.Pki;
using CloudVNA.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Identity;

public sealed class EfCertificateRecoveryRequestStore : ICertificateRecoveryRequestStore
{
    private readonly CloudVnaDbContext _context;

    public EfCertificateRecoveryRequestStore(CloudVnaDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task AddAsync(CertificateRecoveryRequest request, CancellationToken cancellationToken = default)
    {
        _context.CertificateRecoveryRequests.Add(request);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CertificateRecoveryRequest?> FindAsync(Guid tenantId, Guid requestId, CancellationToken cancellationToken = default) =>
        await _context.CertificateRecoveryRequests
            .SingleOrDefaultAsync(r => r.TenantId == tenantId && r.Id == requestId, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<CertificateRecoveryRequest>> ListByCredentialAsync(Guid tenantId, Guid credentialId, CancellationToken cancellationToken = default) =>
        await _context.CertificateRecoveryRequests
            .Where(r => r.TenantId == tenantId && r.CredentialId == credentialId)
            .OrderBy(r => r.RequestedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task SaveAsync(CertificateRecoveryRequest request, CancellationToken cancellationToken = default)
    {
        _context.CertificateRecoveryRequests.Update(request);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
