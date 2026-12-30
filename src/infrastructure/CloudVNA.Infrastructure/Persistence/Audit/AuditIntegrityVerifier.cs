using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Persistence.Audit;

public sealed record AuditIntegrityResult(
    bool IsValid,
    long RecordCount,
    long? FailedSequence,
    string? Expected,
    string? Actual);

/// <summary>审计链完整性校验：校验当前租户序列从 1 连续、逐条 previous_hash 衔接且 entry_hash 可复算。</summary>
public static class AuditIntegrityVerifier
{
    public static async Task<AuditIntegrityResult> VerifyAsync(
        CloudVnaDbContext dbContext,
        string? expectedLatestHash = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        var tenantId = dbContext.RequireTenantId();
        var ownedTransaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            return await VerifyCoreAsync(dbContext, tenantId, expectedLatestHash, cancellationToken);
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    private static async Task<AuditIntegrityResult> VerifyCoreAsync(
        CloudVnaDbContext dbContext,
        Guid tenantId,
        string? expectedLatestHash,
        CancellationToken cancellationToken)
    {
        var rows = await dbContext.AuditLogs.AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.SequenceNo)
            .ToListAsync(cancellationToken);
        long expectedSequence = 1;
        var previousHash = AuditHash.Genesis;
        foreach (var row in rows)
        {
            if (row.SequenceNo != expectedSequence)
                return new AuditIntegrityResult(
                    false, rows.Count, expectedSequence,
                    expectedSequence.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    row.SequenceNo.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (!string.Equals(row.PreviousHash, previousHash, StringComparison.OrdinalIgnoreCase))
                return new AuditIntegrityResult(false, rows.Count, row.SequenceNo, previousHash, row.PreviousHash);
            var entry = new AuditEntry(
                row.AuditId, row.TenantId, row.OccurredAt, row.PrincipalType, row.PrincipalId,
                row.CredentialFingerprint, row.Action, row.TargetType, row.TargetId, row.Outcome,
                row.ReasonCode, row.IpHash, row.CorrelationId, row.MetadataJson);
            var computed = AuditHash.Compute(entry, row.SequenceNo, row.PreviousHash);
            if (!string.Equals(row.EntryHash, computed, StringComparison.Ordinal))
                return new AuditIntegrityResult(false, rows.Count, row.SequenceNo, computed, row.EntryHash);
            previousHash = row.EntryHash;
            expectedSequence++;
        }
        if (expectedLatestHash is not null
            && !string.Equals(previousHash, expectedLatestHash, StringComparison.OrdinalIgnoreCase))
            return new AuditIntegrityResult(false, rows.Count, null, expectedLatestHash, previousHash);
        return new AuditIntegrityResult(true, rows.Count, null, expectedLatestHash, previousHash);
    }
}
