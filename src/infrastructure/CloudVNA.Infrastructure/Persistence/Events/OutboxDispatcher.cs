using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using CloudVNA.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace CloudVNA.Infrastructure.Persistence.Events;

public sealed record OutboxDispatchOptions(
    string WorkerName,
    string ConsumerName,
    int BatchSize = 20,
    TimeSpan? LeaseDuration = null,
    int MaxAttempts = 5,
    Func<int, TimeSpan>? Backoff = null,
    Func<OutboxEnvelope, string, Task>? OnSecurityViolation = null);

public sealed record OutboxDispatchResult(int Claimed, int Dispatched, int Duplicates, int Failed, int DeadLettered);
/// <summary>
/// Outbox 轮询分发原语：按持久化作业租户恢复 SystemJobTenantContext，在事务内 SET LOCAL 后
/// 以 FOR UPDATE SKIP LOCKED 认领租约、调用 Inbox 幂等消费并提交；失败按次数退避/进入 DeadLetter。
/// 崩溃后未确认消息在租约过期后被再次认领，由 Inbox 唯一键保证零重复副作用。
/// </summary>
public sealed class OutboxDispatcher(
    DbContextOptions<CloudVnaDbContext> options,
    ITenantContextAccessor accessor,
    TimeProvider? timeProvider = null)
{
    private const string ClaimSql = """
        WITH due AS (
            SELECT event_id
            FROM events.outbox_message
            WHERE tenant_id = @tenant_id
              AND status IN ('Pending', 'Failed')
              AND available_at <= @now
              AND (locked_until IS NULL OR locked_until < @now)
            ORDER BY available_at, event_id
            LIMIT @batch_size
            FOR UPDATE SKIP LOCKED
        )
        UPDATE events.outbox_message AS m
        SET locked_by = @worker_name,
            locked_until = @locked_until,
            attempt_count = m.attempt_count + 1
        FROM due
        WHERE m.event_id = due.event_id
        RETURNING m.event_id, m.tenant_id, m.aggregate_type, m.aggregate_id, m.event_type,
                  m.schema_version, m.payload, m.payload_sha256, m.correlation_id,
                  m.occurred_at, m.available_at, m.attempt_count;
        """;

    private const string AckSql = """
        UPDATE events.outbox_message
        SET status = 'Dispatched', locked_by = NULL, locked_until = NULL
        WHERE event_id = @event_id AND tenant_id = @tenant_id AND locked_by = @worker_name;
        """;

    private const string FailSql = """
        UPDATE events.outbox_message
        SET status = CASE WHEN attempt_count >= @max_attempts THEN 'DeadLetter' ELSE 'Failed' END,
            available_at = @next_available,
            locked_by = NULL,
            locked_until = NULL
        WHERE event_id = @event_id AND tenant_id = @tenant_id AND locked_by = @worker_name;
        """;

    private const string DeadLetterSecuritySql = """
        UPDATE events.outbox_message
        SET status = 'DeadLetter', locked_by = NULL, locked_until = NULL
        WHERE event_id = @event_id AND tenant_id = @tenant_id AND locked_by = @worker_name;
        """;

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private readonly InboxConsumer _inbox = new(options, accessor, timeProvider);
    public async Task<OutboxDispatchResult> DispatchDueAsync(
        PersistedWorkerJob job,
        OutboxDispatchOptions dispatchOptions,
        Func<CloudVnaDbContext, OutboxEnvelope, CancellationToken, Task> handler,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(dispatchOptions);
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentException.ThrowIfNullOrWhiteSpace(dispatchOptions.WorkerName);
        ArgumentException.ThrowIfNullOrWhiteSpace(dispatchOptions.ConsumerName);
        if (dispatchOptions.BatchSize is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(dispatchOptions), "BatchSize 必须在 1..1000。");
        if (dispatchOptions.MaxAttempts < 1)
            throw new ArgumentOutOfRangeException(nameof(dispatchOptions), "MaxAttempts 必须大于 0。");
        var restored = WorkerTenantContextResolver.Resolve(job);
        var leaseDuration = dispatchOptions.LeaseDuration ?? TimeSpan.FromSeconds(30);
        if (leaseDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(dispatchOptions), "LeaseDuration 必须大于 0。");
        using var scope = accessor.Push(restored);
        var now = _timeProvider.GetUtcNow();
        int claimed = 0, dispatched = 0, duplicates = 0, failed = 0, deadLettered = 0;
        while (true)
        {
            var batch = await InTenantTransactionAsync(
                (context, token) => ClaimAsync(
                    context, restored.TenantId, dispatchOptions, now, now + leaseDuration, token),
                cancellationToken);
            if (batch.Count == 0)
            {
                break;
            }
            claimed += batch.Count;
            foreach (var envelope in batch)
            {
                var violation = OutboxEnvelopeGuard.Validate(envelope, restored.TenantId);
                if (violation is not null)
                {
                    var deadLetteredNow = await InTenantTransactionAsync(
                        (context, token) => ExecuteAsync(
                            context,
                            DeadLetterSecuritySql,
                            token,
                            ("event_id", envelope.EventId),
                            ("tenant_id", envelope.TenantId),
                            ("worker_name", dispatchOptions.WorkerName)),
                        cancellationToken);
                    if (deadLetteredNow > 0)
                    {
                        deadLettered++;
                    }
                    if (dispatchOptions.OnSecurityViolation is not null)
                    {
                        await dispatchOptions.OnSecurityViolation(envelope, violation);
                    }
                    continue;
                }
                try
                {
                    var outcome = await _inbox.ConsumeAsync(
                        envelope, dispatchOptions.ConsumerName, handler, cancellationToken);
                    var acked = await InTenantTransactionAsync(
                        (context, token) => ExecuteAsync(
                            context,
                            AckSql,
                            token,
                            ("event_id", envelope.EventId),
                            ("tenant_id", envelope.TenantId),
                            ("worker_name", dispatchOptions.WorkerName)),
                        cancellationToken);
                    if (acked > 0)
                    {
                        dispatched++;
                        if (outcome == InboxConsumeOutcome.Duplicate)
                        {
                            duplicates++;
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    var backoff = dispatchOptions.Backoff?.Invoke(envelope.AttemptCount)
                        ?? TimeSpan.FromSeconds(Math.Min(60, 1 << Math.Min(6, envelope.AttemptCount)));
                    if (backoff <= TimeSpan.Zero)
                    {
                        backoff = TimeSpan.FromSeconds(1);
                    }

                    var updated = await InTenantTransactionAsync(
                        (context, token) => ExecuteAsync(
                            context,
                            FailSql,
                            token,
                            ("event_id", envelope.EventId),
                            ("tenant_id", envelope.TenantId),
                            ("worker_name", dispatchOptions.WorkerName),
                            ("max_attempts", dispatchOptions.MaxAttempts),
                            ("next_available", now + backoff)),
                        CancellationToken.None);
                    if (updated > 0)
                    {
                        if (envelope.AttemptCount >= dispatchOptions.MaxAttempts)
                        {
                            deadLettered++;
                        }
                        else
                        {
                            failed++;
                        }
                    }
                }
            }
        }

        return new OutboxDispatchResult(claimed, dispatched, duplicates, failed, deadLettered);
    }

    private async Task<T> InTenantTransactionAsync<T>(
        Func<CloudVnaDbContext, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        await using var context = new CloudVnaDbContext(options, accessor);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var result = await action(context, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private static async Task<List<OutboxEnvelope>> ClaimAsync(
        CloudVnaDbContext context,
        Guid tenantId,
        OutboxDispatchOptions dispatchOptions,
        DateTimeOffset now,
        DateTimeOffset lockedUntil,
        CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        await using var command = (NpgsqlCommand)connection.CreateCommand();
        command.Transaction = (NpgsqlTransaction)context.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = ClaimSql;
        command.Parameters.AddWithValue("tenant_id", tenantId);
        command.Parameters.AddWithValue("now", now);
        command.Parameters.AddWithValue("locked_until", lockedUntil);
        command.Parameters.AddWithValue("worker_name", dispatchOptions.WorkerName);
        command.Parameters.AddWithValue("batch_size", dispatchOptions.BatchSize);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var batch = new List<OutboxEnvelope>();
        while (await reader.ReadAsync(cancellationToken))
        {
            batch.Add(new OutboxEnvelope(
                reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetGuid(3),
                reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7),
                reader.GetGuid(8), reader.GetFieldValue<DateTimeOffset>(9),
                reader.GetFieldValue<DateTimeOffset>(10), reader.GetInt32(11)));
        }
        return batch;
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "SQL 仅来自本类私有常量，所有外部输入均通过 NpgsqlParameter 传递。")]
    private static async Task<int> ExecuteAsync(
        CloudVnaDbContext context,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        var connection = context.Database.GetDbConnection();
        await using var command = (NpgsqlCommand)connection.CreateCommand();
        command.Transaction = (NpgsqlTransaction)context.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

internal static class OutboxEnvelopeGuard
{
    public static string? Validate(OutboxEnvelope envelope, Guid expectedTenantId)
    {
        if (envelope.TenantId == Guid.Empty)
        {
            return "empty_tenant_id";
        }
        if (envelope.TenantId != expectedTenantId)
        {
            return "tenant_context_mismatch";
        }
        try
        {
            using var document = JsonDocument.Parse(envelope.Payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
            foreach (var name in new[] { "tenantId", "tenant_id" })
            {
                if (!document.RootElement.TryGetProperty(name, out var property))
                {
                    continue;
                }
                if (property.ValueKind != JsonValueKind.String || !Guid.TryParse(property.GetString(), out var payloadTenant))
                {
                    return "invalid_payload_tenant";
                }
                if (payloadTenant == Guid.Empty)
                {
                    return "empty_payload_tenant";
                }
                if (payloadTenant != envelope.TenantId)
                {
                    return "payload_tenant_mismatch";
                }
            }
            return null;
        }
        catch (JsonException)
        {
            return "invalid_payload";
        }
    }
}
