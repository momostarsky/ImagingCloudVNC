using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Persistence.Events;

/// <summary>
/// Outbox/Inbox 事务写入原语：只向当前 DbContext 追加待持久化记录，不自行 SaveChanges，
/// 由调用方在同一显式事务内与业务变更一起提交，确保业务与事件原子性。
/// </summary>
public sealed class TransactionalEventWriter
{
    public OutboxMessage EnqueueOutbox(CloudVnaDbContext dbContext, OutboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(message);
        EnsureSameTenant(dbContext, message.TenantId);
        dbContext.OutboxMessages.Add(message);
        return message;
    }

    public InboxMessage RecordInbox(CloudVnaDbContext dbContext, InboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(message);
        EnsureSameTenant(dbContext, message.TenantId);
        dbContext.InboxMessages.Add(message);
        return message;
    }

    private static void EnsureSameTenant(CloudVnaDbContext dbContext, Guid tenantId)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Outbox/Inbox 写入必须位于与业务共享的显式数据库事务内。");
        }

        if (dbContext.RequireTenantId() != tenantId)
        {
            throw new InvalidOperationException("Outbox/Inbox 记录的 tenant_id 必须与当前租户上下文一致。");
        }
    }
}
