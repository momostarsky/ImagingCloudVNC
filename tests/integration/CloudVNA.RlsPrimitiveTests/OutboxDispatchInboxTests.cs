using System.Security.Cryptography;
using System.Text;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Events;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// CVNA-M0-T05-S02：Outbox 轮询/租约分发、Inbox 幂等消费与持久化作业租户上下文恢复。
/// </summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M0-T05-S02")]
public sealed class OutboxDispatchInboxTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 29, 14, 0, 0, TimeSpan.Zero);

    private DbContextOptions<CloudVnaDbContext> CreateOptions(string username) =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(
                fixture.BuildConnectionString(username),
                npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    private async Task<Guid> EnqueueAsync(
        TenantContextAccessor accessor,
        Guid tenantId,
        Guid membershipId,
        string eventType,
        DateTimeOffset availableAt)
    {
        var eventId = Guid.NewGuid();
        var payload = "{\"kind\":\"" + eventType + "\"}";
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
        return eventId;
    }

    [Fact]
    public async Task Dispatcher_restores_system_job_tenant_and_processes_outbox_with_inbox_side_effect()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipId, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var eventId = await EnqueueAsync(accessor, TenantA, membershipId, "IngestionCommitted", BaseTime);
            var time = new ManualTimeProvider(BaseTime);
            var dispatcher = new OutboxDispatcher(CreateOptions("cvna_worker"), accessor, time);
            var handlerCalls = 0;
            Guid observedTenant = Guid.Empty;
            TenantContextKind observedKind = TenantContextKind.User;
            string? observedPrincipal = null;
            Guid? observedUserId = Guid.Empty;

            async Task Handler(CloudVnaDbContext context, OutboxEnvelope envelope, CancellationToken cancellationToken)
            {
                handlerCalls++;
                var current = accessor.RequireCurrent();
                observedTenant = current.TenantId;
                observedKind = current.Kind;
                observedPrincipal = current.PrincipalType;
                observedUserId = ((ISystemTenantContext)current).UserId;
                Assert.Equal(TenantA, envelope.TenantId);
                Assert.Equal(TenantA, current.TenantId);
                context.Memberships.Add(new Membership(TenantA, Guid.NewGuid(), Guid.NewGuid()));
                await Task.CompletedTask;
            }

            var result = await dispatcher.DispatchDueAsync(
                new PersistedWorkerJob(TenantA, JobId: Guid.NewGuid()),
                new OutboxDispatchOptions("worker-a", "tenancy-consumer", BatchSize: 10, MaxAttempts: 3),
                Handler);

            Assert.Equal(new OutboxDispatchResult(1, 1, 0, 0, 0), result);
            Assert.Equal(1, handlerCalls);
            Assert.Equal(TenantA, observedTenant);
            Assert.Equal(TenantContextKind.System, observedKind);
            Assert.Equal(TenantPrincipalTypes.SystemJob, observedPrincipal);
            Assert.Null(observedUserId);
            Assert.Null(accessor.Current);
            Assert.Equal(
                "Dispatched:1:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            Assert.Equal(
                "tenancy-consumer:1:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT consumer_name || ':' || count(*)::text || ':' FROM events.inbox_message " +
                    "WHERE event_id = @eventId GROUP BY consumer_name",
                    ("eventId", eventId)));
            Assert.Equal(2, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(
                BaseTime.ToUnixTimeSeconds(),
                await fixture.ScalarSuperuserAsync<long>(
                    "SELECT extract(epoch FROM processed_at)::bigint FROM events.inbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            output.WriteLine(
                "T05-S02 dispatch metrics: claimed=1 dispatched=1 duplicates=0 handlerCalls=1 " +
                "restoredKind=System restoredPrincipal=SystemJob restoredUserId=null " +
                "outboxStatus=Dispatched attemptCount=1 leaseCleared=true inboxRows=1 sideEffectRows=1");
        });
    }

    [Fact]
    public async Task Crash_before_ack_redelivery_is_deduplicated_and_acked_without_repeating_side_effect()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipId, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var eventId = await EnqueueAsync(accessor, TenantA, membershipId, "RedeliveryProbe", BaseTime);
            var time = new ManualTimeProvider(BaseTime);
            var dispatcher = new OutboxDispatcher(CreateOptions("cvna_worker"), accessor, time);
            var handlerCalls = 0;

            async Task Handler(CloudVnaDbContext context, OutboxEnvelope envelope, CancellationToken cancellationToken)
            {
                handlerCalls++;
                context.Memberships.Add(new Membership(TenantA, Guid.NewGuid(), Guid.NewGuid()));
                await Task.CompletedTask;
            }

            var options = new OutboxDispatchOptions(
                "worker-a", "tenancy-consumer", BatchSize: 10, LeaseDuration: TimeSpan.FromSeconds(30), MaxAttempts: 3);
            var first = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(1, 1, 0, 0, 0), first);
            Assert.Equal(1, handlerCalls);

            await fixture.ExecuteSuperuserAsync(
                "UPDATE events.outbox_message SET status = 'Pending', locked_by = 'crashed-worker', " +
                "locked_until = @past, available_at = @now, attempt_count = 1 WHERE event_id = @eventId",
                ("past", BaseTime.AddSeconds(-1)),
                ("now", BaseTime),
                ("eventId", eventId));
            time.UtcNow = BaseTime.AddSeconds(60);
            var second = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);

            Assert.Equal(new OutboxDispatchResult(1, 1, 1, 0, 0), second);
            Assert.Equal(1, handlerCalls);
            Assert.Equal(2, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(1, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(
                "Dispatched:2:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            Assert.Equal(
                "1:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT count(*)::text || ':' FROM events.inbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            output.WriteLine(
                "T05-S02 redelivery metrics: firstDispatched=1 handlerCallsAfterRedelivery=1 " +
                "secondClaimed=1 secondDispatched=1 secondDuplicates=1 outboxStatus=Dispatched " +
                "outboxAttemptCount=2 inboxRows=1 businessSideEffectRows=1");
        });
    }

    [Fact]
    public async Task Expired_worker_lease_is_reclaimed_while_active_lease_is_not_double_claimed()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipId, _) = await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var expiredEventId = await EnqueueAsync(accessor, TenantA, membershipId, "ExpiredLease", BaseTime);
            var activeEventId = await EnqueueAsync(accessor, TenantA, membershipId, "ActiveLease", BaseTime);
            var otherTenantEventId = await EnqueueAsync(accessor, TenantB, Guid.NewGuid(), "OtherTenant", BaseTime);
            await fixture.ExecuteSuperuserAsync(
                "UPDATE events.outbox_message SET locked_by = 'dead-worker', locked_until = @past, " +
                "attempt_count = 1 WHERE event_id = @eventId",
                ("past", BaseTime.AddSeconds(-1)),
                ("eventId", expiredEventId));
            await fixture.ExecuteSuperuserAsync(
                "UPDATE events.outbox_message SET locked_by = 'other-worker', locked_until = @future, " +
                "attempt_count = 1 WHERE event_id = @eventId",
                ("future", BaseTime.AddMinutes(1)),
                ("eventId", activeEventId));

            var time = new ManualTimeProvider(BaseTime);
            var dispatcher = new OutboxDispatcher(CreateOptions("cvna_worker"), accessor, time);
            var processed = new List<Guid>();
            async Task Handler(CloudVnaDbContext context, OutboxEnvelope envelope, CancellationToken cancellationToken)
            {
                processed.Add(envelope.EventId);
                context.Memberships.Add(new Membership(envelope.TenantId, Guid.NewGuid(), Guid.NewGuid()));
                await Task.CompletedTask;
            }

            var options = new OutboxDispatchOptions("worker-a", "tenancy-consumer", BatchSize: 10, MaxAttempts: 3);
            var first = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(1, 1, 0, 0, 0), first);
            Assert.Equal(new[] { expiredEventId }, processed);
            Assert.Equal(
                "Pending:other-worker:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || locked_by || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", activeEventId)));
            Assert.Equal(
                "Pending::",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || coalesce(locked_by, '') || ':' FROM events.outbox_message " +
                    "WHERE event_id = @eventId",
                    ("eventId", otherTenantEventId)));

            time.UtcNow = BaseTime.AddSeconds(61);
            var second = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(1, 1, 0, 0, 0), second);
            Assert.Equal(new[] { expiredEventId, activeEventId }, processed);
            Assert.Equal(
                "Pending::",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || coalesce(locked_by, '') || ':' FROM events.outbox_message " +
                    "WHERE event_id = @eventId",
                    ("eventId", otherTenantEventId)));
            Assert.Equal(4, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            output.WriteLine(
                "T05-S02 lease metrics: expiredLeaseReclaimed=1 activeLeaseSkipped=1 otherTenantSkipped=1 " +
                "processedEvents=2 otherTenantOutboxStatus=Pending inboxRows=2 sideEffectMembershipRows=4");
        });
    }

    [Fact]
    public async Task Handler_failure_backs_off_then_dead_letters_without_leaving_inbox_row()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipId, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var eventId = await EnqueueAsync(accessor, TenantA, membershipId, "AlwaysFails", BaseTime);
            var time = new ManualTimeProvider(BaseTime);
            var dispatcher = new OutboxDispatcher(CreateOptions("cvna_worker"), accessor, time);
            var handlerCalls = 0;
            Task Handler(CloudVnaDbContext context, OutboxEnvelope envelope, CancellationToken cancellationToken)
            {
                handlerCalls++;
                throw new InvalidOperationException("synthetic consumer failure");
            }

            var options = new OutboxDispatchOptions(
                "worker-a",
                "tenancy-consumer",
                BatchSize: 10,
                LeaseDuration: TimeSpan.FromSeconds(30),
                MaxAttempts: 2,
                Backoff: _ => TimeSpan.FromSeconds(30));
            var first = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(1, 0, 0, 1, 0), first);
            Assert.Equal(1, handlerCalls);
            Assert.Equal(
                "Failed:1:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            Assert.Equal(
                BaseTime.AddSeconds(30).ToUnixTimeSeconds(),
                await fixture.ScalarSuperuserAsync<long>(
                    "SELECT extract(epoch FROM available_at)::bigint FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            Assert.Equal(0, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));

            time.UtcNow = BaseTime.AddSeconds(1);
            var tooEarly = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(0, 0, 0, 0, 0), tooEarly);
            Assert.Equal(1, handlerCalls);

            time.UtcNow = BaseTime.AddSeconds(31);
            var second = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(1, 0, 0, 0, 1), second);
            Assert.Equal(2, handlerCalls);
            Assert.Equal(
                "DeadLetter:2:",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT status || ':' || attempt_count || ':' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));
            Assert.Equal(0, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(1, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));

            time.UtcNow = BaseTime.AddMinutes(5);
            var exhausted = await dispatcher.DispatchDueAsync(new PersistedWorkerJob(TenantA), options, Handler);
            Assert.Equal(new OutboxDispatchResult(0, 0, 0, 0, 0), exhausted);
            Assert.Equal(2, handlerCalls);
            output.WriteLine(
                "T05-S02 failure metrics: firstFailed=1 backoffSeconds=30 earlyClaim=0 " +
                "secondDeadLettered=1 handlerCalls=2 inboxRowsAfterFailure=0 businessRowsUnchanged=1");
        });
    }

    private sealed class ManualTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
