using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Audit;
using CloudVNA.Infrastructure.Persistence.Events;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// CVNA-M0-T05-S04：TC-MT-017 原语、Outbox 并发认领、业务中途崩溃回滚重试与 Audit 并发哈希链。
/// </summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M0-T05-S04")]
public sealed class OutboxAuditConcurrencyCrashTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 30, 3, 0, 0, TimeSpan.Zero);

    private DbContextOptions<CloudVnaDbContext> CreateOptions(string username) =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(fixture.BuildConnectionString(username), npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    private async Task<(Guid EventId, string Payload)> EnqueueAsync(
        TenantContextAccessor accessor,
        Guid tenantId,
        Guid membershipId,
        string eventType,
        string payload,
        DateTimeOffset availableAt)
    {
        var eventId = Guid.NewGuid();
        var sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        using (accessor.Push(new UserTenantContext(tenantId, Guid.NewGuid(), membershipId, ["imaging.write"])))
        {
            await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
            await using var transaction = await context.Database.BeginTransactionAsync();
            new TransactionalEventWriter().EnqueueOutbox(
                context,
                new OutboxMessage(
                    eventId, tenantId, "Ingestion", Guid.NewGuid(), eventType, "1.0",
                    payload, sha256, Guid.NewGuid(), availableAt, availableAt));
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        return (eventId, payload);
    }

    private static AuditEntry NewAuditEntry(Guid tenantId, int index) =>
        new(Guid.NewGuid(), tenantId, BaseTime.AddSeconds(index), "User",
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), "cred-v1-sha256", "Concurrent_" + index,
            "Tenant", tenantId.ToString("D"), AuditOutcome.Success, null, "ip-sha256", Guid.NewGuid(),
            "{\"index\":" + index + "}");

    [Fact]
    [Trait("Case", "TC-MT-017")]
    public async Task Envelope_tenant_mismatch_is_dead_lettered_with_security_alert_and_zero_cross_tenant_writes()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var poisonedPayload = "{\"kind\":\"Poisoned\",\"tenantId\":\"" + TenantB.ToString("D") + "\"}";
            var (eventId, payload) = await EnqueueAsync(
                accessor, TenantA, membershipA, "PoisonedPayload", poisonedPayload, BaseTime);

            var alerts = new List<(Guid EventId, string Reason)>();
            var handlerCalls = 0;
            Task Handler(CloudVnaDbContext context, OutboxEnvelope envelope, CancellationToken cancellationToken)
            {
                handlerCalls++;
                context.Memberships.Add(new Membership(envelope.TenantId, Guid.NewGuid(), Guid.NewGuid()));
                return Task.CompletedTask;
            }

            var time = new ManualTimeProvider(BaseTime);
            var dispatcher = new OutboxDispatcher(CreateOptions("cvna_worker"), accessor, time);
            var options = new OutboxDispatchOptions(
                "worker-a", "security-consumer", BatchSize: 10, LeaseDuration: TimeSpan.FromSeconds(30),
                MaxAttempts: 3, Backoff: _ => TimeSpan.FromSeconds(30),
                OnSecurityViolation: (envelope, reason) =>
                {
                    alerts.Add((envelope.EventId, reason));
                    return Task.CompletedTask;
                });
            var result = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);

            Assert.Equal(new OutboxDispatchResult(1, 0, 0, 0, 1), result);
            Assert.Equal(0, handlerCalls);
            Assert.Equal([(eventId, "payload_tenant_mismatch")], alerts);
            Assert.Equal(
                "DeadLetter:1:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            Assert.Equal(0, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(2, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));

            var forgedEnvelope = new OutboxEnvelope(
                eventId, TenantA, "Ingestion", Guid.NewGuid(), "PoisonedPayload", "1.0",
                payload, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant(),
                Guid.NewGuid(), BaseTime, BaseTime, 1);
            var inbox = new InboxConsumer(CreateOptions("cvna_worker"), accessor, time);
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["imaging.write"])))
            {
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => inbox.ConsumeAsync(forgedEnvelope with { TenantId = TenantB }, "forged-consumer", Handler));
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => inbox.ConsumeAsync(forgedEnvelope with { TenantId = Guid.Empty }, "forged-consumer", Handler));
            }
            Assert.Equal(0, handlerCalls);
            Assert.Equal(0, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(2, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(
                "DeadLetter:0:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || (SELECT count(*) FROM events.inbox_message) || ':' " +
                    "FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            output.WriteLine(
                "T05-S04 TC-MT-017 metrics: poisonClaimed=1 deadLettered=1 securityAlerts=1 " +
                "alertReason=payload_tenant_mismatch handlerCalls=0 inboxRows=0 crossTenantWriteRows=0 " +
                "forgedTenantRejected=true emptyTenantRejected=true");
        });
    }

    [Fact]
    public async Task Concurrent_dispatchers_claim_once_and_apply_single_side_effect()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var (eventId, _) = await EnqueueAsync(
                accessor, TenantA, membershipA, "ConcurrentDispatch", "{\"kind\":\"ConcurrentDispatch\"}", BaseTime);
            var handlerCalls = 0;
            async Task Handler(CloudVnaDbContext context, OutboxEnvelope envelope, CancellationToken cancellationToken)
            {
                await Task.Delay(120, cancellationToken);
                Interlocked.Increment(ref handlerCalls);
                context.Memberships.Add(new Membership(envelope.TenantId, Guid.NewGuid(), Guid.NewGuid()));
            }

            var dispatcher1 = new OutboxDispatcher(
                CreateOptions("cvna_worker"), new TenantContextAccessor(), new ManualTimeProvider(BaseTime));
            var dispatcher2 = new OutboxDispatcher(
                CreateOptions("cvna_worker"), new TenantContextAccessor(), new ManualTimeProvider(BaseTime));
            var options1 = new OutboxDispatchOptions("worker-1", "concurrent-consumer", BatchSize: 10);
            var options2 = new OutboxDispatchOptions("worker-2", "concurrent-consumer", BatchSize: 10);
            var task1 = Task.Run(() => dispatcher1.DispatchDueAsync(new PersistedWorkerJob(TenantA), options1, Handler));
            var task2 = Task.Run(() => dispatcher2.DispatchDueAsync(new PersistedWorkerJob(TenantA), options2, Handler));
            var results = await Task.WhenAll(task1, task2);

            Assert.Equal(1, results.Sum(x => x.Claimed));
            Assert.Equal(1, results.Sum(x => x.Dispatched));
            Assert.Equal(0, results.Sum(x => x.Duplicates));
            Assert.Equal(0, results.Sum(x => x.Failed));
            Assert.Equal(0, results.Sum(x => x.DeadLettered));
            Assert.Equal(1, handlerCalls);
            Assert.Equal(2, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(1, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(
                "Dispatched:1:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            output.WriteLine(
                "T05-S04 concurrent dispatch metrics: workers=2 totalClaimed=1 totalDispatched=1 " +
                "handlerCalls=1 inboxRows=1 businessSideEffectRows=1 outboxStatus=Dispatched attemptCount=1");
        });
    }

    [Fact]
    public async Task Crash_mid_handler_rolls_back_inbox_and_business_then_retry_succeeds_once()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var (eventId, _) = await EnqueueAsync(
                accessor, TenantA, membershipA, "MidHandlerCrash", "{\"kind\":\"MidHandlerCrash\"}", BaseTime);
            var time = new ManualTimeProvider(BaseTime);
            var dispatcher = new OutboxDispatcher(CreateOptions("cvna_worker"), accessor, time);
            var handlerCalls = 0;
            Task Handler(CloudVnaDbContext context, OutboxEnvelope envelope, CancellationToken cancellationToken)
            {
                handlerCalls++;
                context.Memberships.Add(new Membership(envelope.TenantId, Guid.NewGuid(), Guid.NewGuid()));
                if (handlerCalls == 1)
                {
                    throw new InvalidOperationException("simulated crash before transaction commit");
                }
                return Task.CompletedTask;
            }

            var options = new OutboxDispatchOptions(
                "worker-a", "crash-consumer", BatchSize: 10, LeaseDuration: TimeSpan.FromSeconds(30),
                MaxAttempts: 3, Backoff: _ => TimeSpan.FromSeconds(10));
            var first = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(1, 0, 0, 1, 0), first);
            Assert.Equal(1, handlerCalls);
            Assert.Equal(1, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(0, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(
                "Failed:1:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            Assert.Equal(
                BaseTime.AddSeconds(10).ToUnixTimeSeconds(),
                await fixture.ScalarSuperuserAsync<long>(
                    "SELECT extract(epoch FROM available_at)::bigint FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));

            time.UtcNow = BaseTime.AddSeconds(11);
            var second = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(1, 1, 0, 0, 0), second);
            Assert.Equal(2, handlerCalls);
            Assert.Equal(2, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(1, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(
                "Dispatched:2:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            output.WriteLine(
                "T05-S04 crash recovery metrics: firstFailed=1 partialBusinessRows=0 partialInboxRows=0 " +
                "backoffSeconds=10 retryDispatched=1 handlerCallsTotal=2 businessRowsFinal=1 inboxRowsFinal=1 " +
                "outboxStatus=Dispatched attemptCount=2");
        });
    }

    [Fact]
    public async Task Concurrent_audit_appends_are_serialized_into_contiguous_hash_chain()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var taskCount = 6;
            var sequences = new ConcurrentBag<long>();
            var tasks = Enumerable.Range(1, taskCount).Select(index => Task.Run(async () =>
            {
                var accessor = new TenantContextAccessor();
                using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["audit.write"])))
                {
                    await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
                    await using var transaction = await context.Database.BeginTransactionAsync();
                    var log = await new AuditWriter().AppendAsync(context, NewAuditEntry(TenantA, index));
                    await context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    sequences.Add(log.SequenceNo);
                }
            })).ToArray();
            await Task.WhenAll(tasks);
            Assert.Equal(Enumerable.Range(1, taskCount).Select(x => (long)x).ToArray(), sequences.OrderBy(x => x).ToArray());

            var readerAccessor = new TenantContextAccessor();
            AuditIntegrityResult result;
            using (readerAccessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["audit.read"])))
            {
                await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), readerAccessor);
                result = await AuditIntegrityVerifier.VerifyAsync(context);
            }
            Assert.True(result.IsValid);
            Assert.Equal(taskCount, result.RecordCount);
            Assert.Matches("^[0-9a-f]{64}$", result.Actual ?? string.Empty);
            Assert.Equal(taskCount, await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(DISTINCT sequence_no) FROM audit.audit_log WHERE tenant_id = @tenantId",
                ("tenantId", TenantA)));
            Assert.Equal(0, await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM audit.audit_log WHERE action LIKE 'Concurrent_%' AND entry_hash !~ '^[0-9a-f]{64}$'"));
            output.WriteLine(
                "T05-S04 concurrent audit metrics: writers=6 serializedSequences=1..6 uniqueSequences=6 " +
                "verifierValid=true recordCount=6 entryHashFormatValid=true");
        });
    }

    private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
