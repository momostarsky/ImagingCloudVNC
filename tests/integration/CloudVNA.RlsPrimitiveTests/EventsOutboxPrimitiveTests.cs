using System.Security.Cryptography;
using System.Text;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Events;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// CVNA-M0-T05-S01：events schema 迁移、Outbox/Inbox 租约状态字段与事务写入原语
/// 在真实 PostgreSQL 16 下的可执行性、同事务原子性与基础租户隔离验证。
/// </summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M0-T05-S01")]
public sealed class EventsOutboxPrimitiveTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private const string ValidOutboxInsert = """
        INSERT INTO events.outbox_message(
            event_id, tenant_id, aggregate_type, aggregate_id, event_type, schema_version,
            payload, payload_sha256, correlation_id, occurred_at, available_at,
            status, attempt_count, locked_by, locked_until)
        VALUES (
            '33333333-3333-3333-3333-333333333333', '11111111-1111-1111-1111-111111111111',
            'Ingestion', '44444444-4444-4444-4444-444444444444', 'TestEvent', '1.0',
            '{"kind":"test"}'::jsonb, repeat('a', 64), '55555555-5555-5555-5555-555555555555',
            now(), now(), 'Pending', 0, NULL, NULL)
        """;

    private DbContextOptions<CloudVnaDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(
                fixture.BuildConnectionString("cvna_app"),
                npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    [Fact]
    public async Task Migration_creates_events_tables_lease_fields_constraints_and_rls()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var outboxColumns = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM information_schema.columns " +
                "WHERE table_schema = 'events' AND table_name = 'outbox_message'");
            var inboxColumns = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM information_schema.columns " +
                "WHERE table_schema = 'events' AND table_name = 'inbox_message'");
            var leaseFields = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM information_schema.columns " +
                "WHERE table_schema = 'events' AND table_name = 'outbox_message' " +
                "AND column_name IN ('locked_by', 'locked_until', 'attempt_count', 'available_at', 'status')");
            var outboxChecks = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid " +
                "JOIN pg_namespace n ON n.oid = t.relnamespace " +
                "WHERE n.nspname = 'events' AND t.relname = 'outbox_message' AND c.contype = 'c'");
            var forcedTables = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                "WHERE n.nspname = 'events' AND c.relname IN ('outbox_message', 'inbox_message') " +
                "AND c.relrowsecurity AND c.relforcerowsecurity");
            var policies = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_policies WHERE schemaname = 'events' " +
                "AND tablename IN ('outbox_message', 'inbox_message') " +
                "AND policyname = 'tenant_isolation_policy'");
            var indexes = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_indexes WHERE schemaname = 'events' " +
                "AND indexname IN ('ix_outbox_message_status_available_at', 'ix_inbox_message_tenant_processed_at')");

            Assert.Equal(15, outboxColumns);
            Assert.Equal(4, inboxColumns);
            Assert.Equal(5, leaseFields);
            Assert.Equal(3, outboxChecks);
            Assert.Equal(2, forcedTables);
            Assert.Equal(2, policies);
            Assert.Equal(2, indexes);

            var readiness = await fixture.RunReadinessCheckAsync("cvna_app");
            Assert.True(readiness.IsHealthy, string.Join(" | ", readiness.Failures));

            var invalidStatus = await Assert.ThrowsAsync<PostgresException>(() =>
                fixture.ExecuteSuperuserAsync(ValidOutboxInsert.Replace("'Pending'", "'Bogus'", StringComparison.Ordinal)));
            Assert.Equal("23514", invalidStatus.SqlState);
            Assert.Equal("ck_outbox_message_status", invalidStatus.ConstraintName);

            var invalidLease = await Assert.ThrowsAsync<PostgresException>(() =>
                fixture.ExecuteSuperuserAsync(ValidOutboxInsert.Replace(
                    "'Pending', 0, NULL, NULL", "'Pending', 0, 'worker-1', NULL", StringComparison.Ordinal)));
            Assert.Equal("23514", invalidLease.SqlState);
            Assert.Equal("ck_outbox_message_lease_pair", invalidLease.ConstraintName);

            var invalidAttempts = await Assert.ThrowsAsync<PostgresException>(() =>
                fixture.ExecuteSuperuserAsync(ValidOutboxInsert.Replace(
                    "'Pending', 0", "'Pending', -1", StringComparison.Ordinal)));
            Assert.Equal("23514", invalidAttempts.SqlState);
            Assert.Equal("ck_outbox_message_attempt_count", invalidAttempts.ConstraintName);

            Assert.Equal(
                0,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.outbox_message"));
            Assert.Equal(
                0,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            output.WriteLine(
                "T05-S01 migration metrics: outboxColumns=15 inboxColumns=4 leaseFields=5 checkConstraints=3 " +
                $"rlsForcedTables={forcedTables} policies={policies} indexes={indexes} " +
                "invalidStatus=23514 invalidLease=23514 invalidAttempts=23514 insertsPersisted=0 readinessHealthy=true");
        });
    }

    [Fact]
    public async Task Business_write_and_outbox_inbox_commit_or_rollback_atomically_in_same_transaction()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipId, _) = await fixture.SeedTenantAsync(TenantA);
            var options = CreateOptions();
            var accessor = new TenantContextAccessor();
            var writer = new TransactionalEventWriter();
            var eventId = Guid.NewGuid();
            var inboxEventId = Guid.NewGuid();
            var correlationId = Guid.NewGuid();
            var committedMembershipId = Guid.NewGuid();
            var occurredAt = new DateTimeOffset(2026, 12, 29, 13, 40, 0, TimeSpan.Zero);
            var payload = "{\"kind\":\"IngestionCommitted\",\"sessionId\":\"sample-001\"}";
            var payloadSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipId, ["imaging.write"])))
            {
                await using var context = new CloudVnaDbContext(options, accessor);
                await using var transaction = await context.Database.BeginTransactionAsync();
                context.Memberships.Add(new Membership(TenantA, committedMembershipId, Guid.NewGuid()));
                writer.EnqueueOutbox(
                    context,
                    new OutboxMessage(
                        eventId,
                        TenantA,
                        "Ingestion",
                        Guid.NewGuid(),
                        "IngestionCommitted",
                        "1.0",
                        payload,
                        payloadSha256,
                        correlationId,
                        occurredAt,
                        occurredAt.AddSeconds(5)));
                writer.RecordInbox(
                    context,
                    new InboxMessage("dicom-indexer", inboxEventId, TenantA, occurredAt));
                await context.SaveChangesAsync();
                await transaction.CommitAsync();
            }

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipId, ["imaging.read"])))
            {
                await using var verifyContext = new CloudVnaDbContext(options, accessor);
                await using var verifyTransaction = await verifyContext.Database.BeginTransactionAsync();
                var storedOutbox = await verifyContext.OutboxMessages.AsNoTracking()
                    .SingleAsync(message => message.EventId == eventId);
                var storedInbox = await verifyContext.InboxMessages.AsNoTracking()
                    .SingleAsync(message => message.EventId == inboxEventId);

                Assert.Equal(OutboxMessageStatus.Pending, storedOutbox.Status);
                Assert.Equal(0, storedOutbox.AttemptCount);
                Assert.Null(storedOutbox.LockedBy);
                Assert.Null(storedOutbox.LockedUntil);
                Assert.Equal(payloadSha256, storedOutbox.PayloadSha256);
                Assert.Equal(occurredAt, storedOutbox.OccurredAt);
                Assert.Equal(occurredAt.AddSeconds(5), storedOutbox.AvailableAt);
                Assert.Equal("dicom-indexer", storedInbox.ConsumerName);
                Assert.Equal(TenantA, storedInbox.TenantId);
                await verifyTransaction.CommitAsync();
            }

            Assert.Equal(
                2,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(
                1,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.outbox_message"));
            Assert.Equal(
                1,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(
                "IngestionCommitted",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT payload ->> 'kind' FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", eventId)));

            var rolledBackMemberId = Guid.NewGuid();
            var rolledBackEventId = Guid.NewGuid();
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipId, ["imaging.write"])))
            {
                await using var context = new CloudVnaDbContext(options, accessor);
                await using var transaction = await context.Database.BeginTransactionAsync();
                context.Memberships.Add(new Membership(TenantA, rolledBackMemberId, Guid.NewGuid()));
                writer.EnqueueOutbox(
                    context,
                    new OutboxMessage(
                        rolledBackEventId,
                        TenantA,
                        "Ingestion",
                        Guid.NewGuid(),
                        "RollbackProbe",
                        "1.0",
                        payload,
                        payloadSha256,
                        Guid.NewGuid(),
                        occurredAt,
                        occurredAt));
                writer.RecordInbox(
                    context,
                    new InboxMessage("dicom-indexer", rolledBackEventId, TenantA, occurredAt));
                await context.SaveChangesAsync();
                await transaction.RollbackAsync();
            }

            Assert.Equal(
                2,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(
                1,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.outbox_message"));
            Assert.Equal(
                1,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(
                0,
                await fixture.ScalarSuperuserAsync<long>(
                    "SELECT count(*) FROM tenancy.membership WHERE id = @id",
                    ("id", rolledBackMemberId)));
            Assert.Equal(
                0,
                await fixture.ScalarSuperuserAsync<long>(
                    "SELECT count(*) FROM events.outbox_message WHERE event_id = @eventId",
                    ("eventId", rolledBackEventId)));
            output.WriteLine(
                "T05-S01 transaction metrics: committedBusinessRows=2 committedOutboxRows=1 committedInboxRows=1 " +
                "payloadKind=IngestionCommitted status=Pending attemptCount=0 leaseFields=null " +
                "rollbackBusinessDelta=0 rollbackOutboxDelta=0 rollbackInboxDelta=0");
        });
    }

    [Fact]
    public async Task Writer_guards_transaction_and_tenant_and_events_are_rls_isolated()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipId, _) = await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var options = CreateOptions();
            var accessor = new TenantContextAccessor();
            var writer = new TransactionalEventWriter();
            var occurredAt = DateTimeOffset.UtcNow;
            var payloadSha256 = Convert.ToHexString(SHA256.HashData("{}"u8)).ToLowerInvariant();
            var eventId = Guid.NewGuid();

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipId, ["imaging.write"])))
            {
                await using (var noTransactionContext = new CloudVnaDbContext(options, accessor))
                {
                    var noTransaction = Assert.Throws<InvalidOperationException>(() =>
                        writer.EnqueueOutbox(
                            noTransactionContext,
                            new OutboxMessage(
                                eventId, TenantA, "Ingestion", Guid.NewGuid(), "GuardProbe", "1.0",
                                "{}", payloadSha256, Guid.NewGuid(), occurredAt, occurredAt)));
                    Assert.Contains("显式数据库事务", noTransaction.Message, StringComparison.Ordinal);
                }

                await using (var context = new CloudVnaDbContext(options, accessor))
                {
                    await using var transaction = await context.Database.BeginTransactionAsync();
                    var crossTenant = Assert.Throws<InvalidOperationException>(() =>
                        writer.EnqueueOutbox(
                            context,
                            new OutboxMessage(
                                Guid.NewGuid(), TenantB, "Ingestion", Guid.NewGuid(), "CrossTenantProbe", "1.0",
                                "{}", payloadSha256, Guid.NewGuid(), occurredAt, occurredAt)));
                    Assert.Contains("当前租户上下文", crossTenant.Message, StringComparison.Ordinal);

                    writer.EnqueueOutbox(
                        context,
                        new OutboxMessage(
                            eventId, TenantA, "Ingestion", Guid.NewGuid(), "IsolationProbe", "1.0",
                            "{\"kind\":\"IsolationProbe\"}", payloadSha256, Guid.NewGuid(), occurredAt, occurredAt));
                    writer.RecordInbox(
                        context,
                        new InboxMessage("outbox-probe", eventId, TenantA, occurredAt));
                    await context.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
            }

            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), Guid.NewGuid(), ["imaging.read"])))
            {
                await using var context = new CloudVnaDbContext(options, accessor);
                await using var transaction = await context.Database.BeginTransactionAsync();
                var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                var transactionHandle = (NpgsqlTransaction)transaction.GetDbTransaction();
                Assert.Equal(0, await context.OutboxMessages.AsNoTracking().CountAsync());
                Assert.Equal(0, await context.InboxMessages.AsNoTracking().CountAsync());
                Assert.Equal(
                    0,
                    await RlsDatabaseFixture.ScalarAsync<long>(
                        connection, transactionHandle, "SELECT count(*) FROM events.outbox_message"));
                Assert.Equal(
                    0,
                    await RlsDatabaseFixture.ScalarAsync<long>(
                        connection, transactionHandle, "SELECT count(*) FROM events.inbox_message"));

                var crossInsert = await Assert.ThrowsAsync<PostgresException>(() =>
                    RlsDatabaseFixture.ExecuteAsync(connection, transactionHandle, ValidOutboxInsert));
                Assert.Equal("42501", crossInsert.SqlState);
                await transaction.RollbackAsync();
            }

            await using (var noContext = new CloudVnaDbContext(options))
            {
                Assert.Equal(0, await noContext.OutboxMessages.AsNoTracking().CountAsync());
                Assert.Equal(0, await noContext.InboxMessages.AsNoTracking().CountAsync());
            }

            await using var appConnection = await fixture.OpenAsync("cvna_app");
            Assert.Equal(
                0,
                await RlsDatabaseFixture.ScalarAsync<long>(appConnection, "SELECT count(*) FROM events.outbox_message"));
            Assert.Equal(
                0,
                await RlsDatabaseFixture.ScalarAsync<long>(appConnection, "SELECT count(*) FROM events.inbox_message"));
            Assert.Equal(
                1,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM events.outbox_message"));
            output.WriteLine(
                "T05-S01 isolation metrics: noTransactionRejected=true crossTenantWriterRejected=true " +
                "tenantBVisibleOutbox=0 tenantBVisibleInbox=0 crossTenantInsertSqlState=42501 " +
                "noContextVisibleOutbox=0 noContextVisibleInbox=0 superuserOutboxRows=1");
        });
    }
}
