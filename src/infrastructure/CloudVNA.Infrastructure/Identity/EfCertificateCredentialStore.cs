using System.Data.Common;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using CloudVNA.Modules.Identity.Application.Pki;
using CloudVNA.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CloudVNA.Infrastructure.Identity;

/// <summary>
/// PostgreSQL 证书凭证存储：普通读写通过 EF Core（受租户全局过滤器与 RLS 约束）；
/// 激活通过显式事务 + 事务级 app.tenant_id + 单条条件 UPDATE 原子完成，并发仅一次迁移。
/// </summary>
public sealed class EfCertificateCredentialStore : ICertificateCredentialStore
{
    private readonly CloudVnaDbContext _context;

    public EfCertificateCredentialStore(CloudVnaDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task AddAsync(CertificateCredential credential, CancellationToken cancellationToken = default)
    {
        _context.CertificateCredentials.Add(credential);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CertificateCredential?> FindAsync(Guid tenantId, Guid credentialId, CancellationToken cancellationToken = default) =>
        await _context.CertificateCredentials
            .SingleOrDefaultAsync(c => c.TenantId == tenantId && c.Id == credentialId, cancellationToken)
            .ConfigureAwait(false);

    public async Task<CertificateCredential?> FindByDerSha256Async(Guid tenantId, string derSha256, CancellationToken cancellationToken = default) =>
        await _context.CertificateCredentials
            .SingleOrDefaultAsync(c => c.TenantId == tenantId && c.DerSha256 == derSha256, cancellationToken)
            .ConfigureAwait(false);

    public async Task<CertificateCredential?> FindBySerialAsync(Guid tenantId, string serialNumber, CancellationToken cancellationToken = default) =>
        await _context.CertificateCredentials
            .SingleOrDefaultAsync(c => c.TenantId == tenantId && c.SerialNumber == serialNumber, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<CertificateCredential>> ListByGatewayAsync(Guid tenantId, Guid gatewayId, CancellationToken cancellationToken = default) =>
        await _context.CertificateCredentials
            .Where(c => c.TenantId == tenantId && c.GatewayId == gatewayId)
            .OrderBy(c => c.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task SaveAsync(CertificateCredential credential, CancellationToken cancellationToken = default)
    {
        _context.CertificateCredentials.Update(credential);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<CertificateActivationAttempt> TryActivateAtomicAsync(
        Guid tenantId,
        string derSha256,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await TenantRlsSession.SetLocalAsync(_context, tenantId, cancellationToken).ConfigureAwait(false);
        var connection = _context.Database.GetDbConnection();
        int affected;
        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction.GetDbTransaction();
            update.CommandText =
                "UPDATE identity.certificate_credential SET status = 'Active', activated_at = @now " +
                "WHERE tenant_id = @tenantId AND der_sha256 = @derSha AND status = 'PendingActivation' " +
                "AND not_before <= @now AND not_after > @now";
            AddParameter(update, "now", now);
            AddParameter(update, "tenantId", tenantId);
            AddParameter(update, "derSha", derSha256);
            affected = await update.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        var credential = await _context.CertificateCredentials
            .SingleOrDefaultAsync(c => c.TenantId == tenantId && c.DerSha256 == derSha256, cancellationToken)
            .ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        if (credential is null)
            return new CertificateActivationAttempt(CertificateActivationOutcome.NotFound, null);
        if (affected == 1)
            return new CertificateActivationAttempt(CertificateActivationOutcome.Activated, credential);
        return credential.Status switch
        {
            CertificateStatus.Active => new CertificateActivationAttempt(CertificateActivationOutcome.AlreadyActive, credential),
            CertificateStatus.Revoked or CertificateStatus.Superseded => new CertificateActivationAttempt(CertificateActivationOutcome.Revoked, credential),
            CertificateStatus.Expired => new CertificateActivationAttempt(CertificateActivationOutcome.Expired, credential),
            CertificateStatus.PendingActivation when now >= credential.NotAfter => new CertificateActivationAttempt(CertificateActivationOutcome.Expired, credential),
            CertificateStatus.PendingActivation when now < credential.NotBefore => new CertificateActivationAttempt(CertificateActivationOutcome.PendingButNotYetValid, credential),
            _ => new CertificateActivationAttempt(CertificateActivationOutcome.NotFound, credential),
        };
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
