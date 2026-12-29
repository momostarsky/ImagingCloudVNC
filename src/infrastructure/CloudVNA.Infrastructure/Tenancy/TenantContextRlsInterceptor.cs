using System.Data.Common;
using System.Runtime.CompilerServices;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using CloudVNA.Modules.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace CloudVNA.Infrastructure.Tenancy;

public sealed class TenantContextViolationException(string message) : InvalidOperationException(message);

/// <summary>DbContext 租户守卫：事务开始设置本地租户、SaveChanges 自动事务/归属校验、缺上下文拒绝。</summary>
public sealed class TenantContextRlsInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private static readonly ConditionalWeakTable<DbContext, IDbContextTransaction> OwnedTransactions = new();
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        BeginAndValidateAsync(eventData.Context, CancellationToken.None).AsTask().GetAwaiter().GetResult();
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        BeginAndValidateAsync(eventData.Context, cancellationToken);
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result) =>
        CompleteAsync(eventData.Context, result, CancellationToken.None).AsTask().GetAwaiter().GetResult();
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
        CompleteAsync(eventData.Context, result, cancellationToken);
    public override void SaveChangesFailed(DbContextErrorEventData eventData) =>
        FailAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData, CancellationToken cancellationToken = default) =>
        FailAsync(eventData.Context, cancellationToken);
    public DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction transaction)
    {
        EnsureLocalAsync(connection, eventData, transaction, CancellationToken.None).GetAwaiter().GetResult();
        return transaction;
    }
    public async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction transaction, CancellationToken cancellationToken = default)
    {
        await EnsureLocalAsync(connection, eventData, transaction, cancellationToken).ConfigureAwait(false);
        return transaction;
    }

    private static async ValueTask<InterceptionResult<int>> BeginAndValidateAsync(DbContext? context, CancellationToken cancellationToken)
    {
        var dbContext = RequireContext(context);
        EnsureTenantEntities(dbContext);
        if (dbContext.Database.CurrentTransaction is null && !OwnedTransactions.TryGetValue(dbContext, out _))
        {
            var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            OwnedTransactions.Add(dbContext, transaction);
        }
        return default;
    }

    private static async ValueTask<int> CompleteAsync(DbContext? context, int result, CancellationToken cancellationToken)
    {
        if (context is not null && OwnedTransactions.TryGetValue(context, out var transaction))
        {
            OwnedTransactions.Remove(context);
            try { await transaction.CommitAsync(cancellationToken).ConfigureAwait(false); }
            finally { await transaction.DisposeAsync().ConfigureAwait(false); }
        }
        return result;
    }

    private static async Task FailAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context is not null && OwnedTransactions.TryGetValue(context, out var transaction))
        {
            OwnedTransactions.Remove(context);
            try { await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false); }
            finally { await transaction.DisposeAsync().ConfigureAwait(false); }
        }
    }

    private static void EnsureTenantEntities(CloudVnaDbContext context)
    {
        var tenantId = context.RequireTenantId();
        foreach (var entry in context.ChangeTracker.Entries<ITenantScoped>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            var property = entry.Property<Guid>(nameof(ITenantScoped.TenantId));
            if (entry.State == EntityState.Added)
            {
                if (property.CurrentValue == Guid.Empty) property.CurrentValue = tenantId;
                else if (property.CurrentValue != tenantId)
                    throw new TenantContextViolationException("新增实体 TenantId 与当前租户上下文不一致，已拒绝写入。");
            }
            else if (property.OriginalValue != tenantId || property.CurrentValue != tenantId)
                throw new TenantContextViolationException("修改/删除实体的 TenantId 与当前租户上下文不一致，已拒绝写入。");
        }
    }

    private static async Task EnsureLocalAsync(DbConnection connection, TransactionEndEventData eventData, DbTransaction transaction, CancellationToken cancellationToken)
    {
        var dbContext = RequireContext(eventData.Context);
        var tenantId = dbContext.RequireTenantId();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant_id, true)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "tenant_id";
        parameter.Value = tenantId.ToString("D");
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        dbContext.ApplySessionTenant(tenantId);
    }

    private static CloudVnaDbContext RequireContext(DbContext? context) =>
        context as CloudVnaDbContext ?? throw new InvalidOperationException("租户上下文拦截器只能用于 CloudVnaDbContext。");
}

public static class TenantContextOptionsExtensions
{
    public static DbContextOptionsBuilder<CloudVnaDbContext> AddTenantContextEnforcement(
        this DbContextOptionsBuilder<CloudVnaDbContext> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.AddInterceptors(new TenantRlsCommandInterceptor(), new TenantContextRlsInterceptor());
        return builder;
    }
}
