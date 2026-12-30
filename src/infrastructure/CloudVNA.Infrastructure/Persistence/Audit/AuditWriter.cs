using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Persistence.Audit;

/// <summary>
/// audit.audit_log 写入原语：在调用方显式事务内按租户串行领取下一 sequence_no，
/// 计算 previous_hash/entry_hash 链并追加到当前 DbContext，不自行 SaveChanges。
/// </summary>
public sealed class AuditWriter
{
    public async Task<AuditLog> AppendAsync(
        CloudVnaDbContext dbContext,
        AuditEntry entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(entry);
        if (dbContext.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Audit 写入必须位于显式数据库事务内。");
        var tenantId = dbContext.RequireTenantId();
        if (tenantId != entry.TenantId)
            throw new InvalidOperationException("Audit 记录的 tenant_id 必须与当前租户上下文一致。");
        var lockKey = "audit:" + tenantId.ToString("D");
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);
        var latest = await dbContext.AuditLogs.AsNoTracking()
            .OrderByDescending(x => x.SequenceNo)
            .Select(x => new { x.SequenceNo, x.EntryHash })
            .FirstOrDefaultAsync(cancellationToken);
        var lastSequence = latest?.SequenceNo ?? 0L;
        var previousHash = latest?.EntryHash ?? AuditHash.Genesis;
        var pending = dbContext.AuditLogs.Local
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.SequenceNo)
            .FirstOrDefault();
        if (pending is not null && pending.SequenceNo >= lastSequence)
        {
            lastSequence = pending.SequenceNo;
            previousHash = pending.EntryHash;
        }
        var sequenceNo = lastSequence + 1;
        var entryHash = AuditHash.Compute(entry, sequenceNo, previousHash);
        var log = new AuditLog(entry, sequenceNo, previousHash, entryHash);
        dbContext.AuditLogs.Add(log);
        return log;
    }
}
