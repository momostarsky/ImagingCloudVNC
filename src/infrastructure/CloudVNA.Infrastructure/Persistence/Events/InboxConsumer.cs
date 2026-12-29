using CloudVNA.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Persistence.Events;

public enum InboxConsumeOutcome
{
    Processed,
    Duplicate,
}

/// <summary>
/// Inbox 幂等消费原语：在同一显式事务内先抢占 (consumer_name, event_id) 唯一键，
/// 成功后再执行业务处理器并 SaveChanges/提交；重复投递直接返回 Duplicate 且不执行处理器。
/// </summary>
public sealed class InboxConsumer(
    DbContextOptions<CloudVnaDbContext> options,
    ITenantContextAccessor accessor,
    TimeProvider? timeProvider = null)
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    public async Task<InboxConsumeOutcome> ConsumeAsync(
        OutboxEnvelope envelope,
        string consumerName,
        Func<CloudVnaDbContext, OutboxEnvelope, CancellationToken, Task> handler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentException.ThrowIfNullOrWhiteSpace(consumerName);
        ArgumentNullException.ThrowIfNull(handler);
        if (accessor.RequireCurrent().TenantId != envelope.TenantId)
            throw new InvalidOperationException("事件 tenant_id 与当前恢复的租户上下文不一致，拒绝消费。");
        await using var context = new CloudVnaDbContext(options, accessor);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var inserted = await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO events.inbox_message (consumer_name, event_id, tenant_id, processed_at)
            VALUES ({consumerName}, {envelope.EventId}, {envelope.TenantId}, {_timeProvider.GetUtcNow()})
            ON CONFLICT (consumer_name, event_id) DO NOTHING
            """,
            cancellationToken);
        if (inserted == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return InboxConsumeOutcome.Duplicate;
        }
        await handler(context, envelope, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return InboxConsumeOutcome.Processed;
    }
}
