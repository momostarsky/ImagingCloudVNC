using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Audit;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// CVNA-M0-T05-S03：audit schema 只追加表、DB 禁改触发器/权限与哈希链写入/校验原语。
/// </summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M0-T05-S03")]
public sealed class AuditAppendOnlyTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 29, 14, 30, 0, TimeSpan.Zero);
    private const string GenesisHash = "0000000000000000000000000000000000000000000000000000000000000000";

    private DbContextOptions<CloudVnaDbContext> CreateOptions(string username) =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(fixture.BuildConnectionString(username), npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    private static AuditEntry NewEntry(
        Guid tenantId,
        int offsetSeconds,
        string action,
        AuditOutcome outcome = AuditOutcome.Success,
        string metadata = "{\"source\":\"t05-s03\"}")
    {
        return new AuditEntry(
            Guid.NewGuid(), tenantId, BaseTime.AddSeconds(offsetSeconds), "User",
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), "cred-v1-sha256", action,
            "Tenant", tenantId.ToString("D"), outcome, null, "ip-sha256", Guid.NewGuid(), metadata);
    }

    private async Task<List<AuditLog>> AppendAsync(
        TenantContextAccessor accessor,
        Guid tenantId,
        Guid membershipId,
        IReadOnlyList<AuditEntry> entries)
    {
        using (accessor.Push(new UserTenantContext(tenantId, Guid.NewGuid(), membershipId, ["audit.write"])))
        {
            await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
            await using var transaction = await context.Database.BeginTransactionAsync();
            var writer = new AuditWriter();
            var appended = new List<AuditLog>();
            foreach (var entry in entries)
            {
                appended.Add(await writer.AppendAsync(context, entry));
            }
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return appended;
        }
    }

    [Fact]
    public async Task Migration_creates_append_only_audit_log_with_constraints_triggers_permissions_and_rls()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var columns = await fixture.ScalarSuperuserAsync<string>(
                "SELECT string_agg(column_name, ',' ORDER BY ordinal_position) FROM information_schema.columns " +
                "WHERE table_schema = 'audit' AND table_name = 'audit_log'");
            Assert.Equal(
                "audit_id,sequence_no,occurred_at,principal_type,principal_id,credential_fingerprint,action," +
                "target_type,target_id,outcome,reason_code,ip_hash,correlation_id,metadata,previous_hash," +
                "entry_hash,tenant_id",
                columns);
            Assert.Equal(4, await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_constraint c JOIN pg_class r ON r.oid = c.conrelid " +
                "JOIN pg_namespace n ON n.oid = r.relnamespace WHERE n.nspname = 'audit' " +
                "AND r.relname = 'audit_log' AND c.contype = 'c'"));
            Assert.Equal(1, await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                "WHERE n.nspname = 'audit' AND c.relname = 'audit_log' " +
                "AND c.relrowsecurity AND c.relforcerowsecurity"));
            Assert.Equal(1, await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_policies WHERE schemaname = 'audit' AND tablename = 'audit_log' " +
                "AND policyname = 'tenant_isolation_policy' AND 'cvna_app' = ANY(roles) " +
                "AND 'cvna_worker' = ANY(roles) AND cmd = 'ALL' AND permissive = 'PERMISSIVE' " +
                "AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'"));
            Assert.Equal(2, await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid " +
                "JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'audit' " +
                "AND c.relname = 'audit_log' AND NOT t.tgisinternal AND t.tgname IN " +
                "('trg_audit_log_no_update_delete', 'trg_audit_log_no_truncate')"));
            Assert.Equal(4, await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_indexes WHERE schemaname = 'audit' AND tablename = 'audit_log' " +
                "AND indexname NOT LIKE 'PK_%'"));
            var privileges = await fixture.ScalarSuperuserAsync<string>(
                "SELECT concat_ws(':', " +
                "has_schema_privilege('cvna_app', 'audit', 'USAGE'), " +
                "has_table_privilege('cvna_app', 'audit.audit_log', 'SELECT'), " +
                "has_table_privilege('cvna_app', 'audit.audit_log', 'INSERT'), " +
                "has_table_privilege('cvna_app', 'audit.audit_log', 'UPDATE'), " +
                "has_table_privilege('cvna_app', 'audit.audit_log', 'DELETE'), " +
                "has_table_privilege('cvna_app', 'audit.audit_log', 'TRUNCATE'), " +
                "has_table_privilege('cvna_worker', 'audit.audit_log', 'INSERT'), " +
                "has_table_privilege('cvna_worker', 'audit.audit_log', 'UPDATE'), " +
                "has_table_privilege('cvna_worker', 'audit.audit_log', 'DELETE'), " +
                "has_table_privilege('cvna_worker', 'audit.audit_log', 'TRUNCATE'), " +
                "has_table_privilege('cvna_migrator', 'audit.audit_log', 'UPDATE'), " +
                "has_table_privilege('cvna_migrator', 'audit.audit_log', 'DELETE'))");
            Assert.Equal("t:t:t:f:f:f:t:f:f:f:t:t", privileges);
            output.WriteLine(
                "T05-S03 schema metrics: columns=17 checks=4 rlsForced=1 policies=1 triggers=2 indexes=4 " +
                "privileges=" + privileges);
        });
    }

    [Fact]
    public async Task Audit_writer_builds_per_tenant_hash_chain_and_verifier_accepts_untampered_chain()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var (membershipB, _) = await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var entriesA = new[]
            {
                NewEntry(TenantA, 0, "Login"),
                NewEntry(TenantA, 1, "RecordRead"),
                NewEntry(TenantA, 2, "Export", AuditOutcome.Denied, "{\"reason\":\"policy\"}"),
            };
            var logsA = await AppendAsync(accessor, TenantA, membershipA, entriesA);
            var logsB = await AppendAsync(accessor, TenantB, membershipB, [NewEntry(TenantB, 0, "Login")]);
            Assert.Equal(new long[] { 1, 2, 3 }, logsA.Select(x => x.SequenceNo).ToArray());
            Assert.Equal(GenesisHash, logsA[0].PreviousHash);
            Assert.Equal(logsA[0].EntryHash, logsA[1].PreviousHash);
            Assert.Equal(logsA[1].EntryHash, logsA[2].PreviousHash);
            Assert.All(logsA.Concat(logsB), log => Assert.Matches("^[0-9a-f]{64}$", log.EntryHash));
            Assert.Equal(1, logsB[0].SequenceNo);
            Assert.Equal(GenesisHash, logsB[0].PreviousHash);

            var lastHashA = logsA[2].EntryHash;
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["audit.read"])))
            {
                await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
                await using var transaction = await context.Database.BeginTransactionAsync();
                Assert.Equal(3, await context.AuditLogs.CountAsync());
                var result = await AuditIntegrityVerifier.VerifyAsync(context, lastHashA);
                Assert.True(result.IsValid);
                Assert.Equal(3, result.RecordCount);
                Assert.Equal(lastHashA, result.Actual);
                Assert.Null(result.FailedSequence);
                await transaction.RollbackAsync();
            }
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["audit.read"])))
            {
                await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
                await using var transaction = await context.Database.BeginTransactionAsync();
                Assert.Equal(1, await context.AuditLogs.CountAsync());
                var result = await AuditIntegrityVerifier.VerifyAsync(context, logsB[0].EntryHash);
                Assert.True(result.IsValid);
                Assert.Equal(1, result.RecordCount);
                Assert.All(await context.AuditLogs.ToListAsync(), row => Assert.Equal(TenantB, row.TenantId));
                await transaction.RollbackAsync();
            }
            await using (var noContext = new CloudVnaDbContext(CreateOptions("cvna_app")))
            {
                Assert.Equal(0, await noContext.AuditLogs.CountAsync());
                await Assert.ThrowsAsync<TenantContextMissingException>(
                    () => AuditIntegrityVerifier.VerifyAsync(noContext));
            }
            var superuserRows = await fixture.ScalarSuperuserAsync<string>(
                "SELECT string_agg(tenant_id::text || ':' || sequence_no || ':' || previous_hash || ':' || " +
                "entry_hash, '|' ORDER BY tenant_id, sequence_no) FROM audit.audit_log");
            Assert.Contains(TenantA.ToString("D") + ":1:" + GenesisHash + ":" + logsA[0].EntryHash, superuserRows);
            Assert.Contains(TenantA.ToString("D") + ":3:" + logsA[1].EntryHash + ":" + lastHashA, superuserRows);
            Assert.Contains(TenantB.ToString("D") + ":1:" + GenesisHash + ":" + logsB[0].EntryHash, superuserRows);

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["imaging.write"])))
            {
                await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
                var writer = new AuditWriter();
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => writer.AppendAsync(context, NewEntry(TenantA, 3, "NoTransaction")));
                await using var transaction = await context.Database.BeginTransactionAsync();
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => writer.AppendAsync(context, NewEntry(TenantB, 4, "CrossTenant")));
                await transaction.RollbackAsync();
            }
            Assert.Equal(4, await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM audit.audit_log"));
            output.WriteLine(
                "T05-S03 chain metrics: tenantAEntries=3 tenantBEntries=1 sequencesA=1,2,3 sequenceB=1 " +
                "genesisLinked=true verifierAValid=true verifierBValid=true noContextRows=0 " +
                "crossTenantRejected=true noTransactionRejected=true superuserRows=4");
        });
    }

    [Fact]
    public async Task Verifier_detects_tampered_metadata_and_deleted_middle_sequence_after_trigger_bypass()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var (membershipB, _) = await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            await AppendAsync(accessor, TenantA, membershipA,
            [
                NewEntry(TenantA, 0, "A1"),
                NewEntry(TenantA, 1, "A2"),
                NewEntry(TenantA, 2, "A3"),
            ]);
            await AppendAsync(accessor, TenantB, membershipB,
            [
                NewEntry(TenantB, 0, "B1"),
                NewEntry(TenantB, 1, "B2"),
                NewEntry(TenantB, 2, "B3"),
            ]);
            await fixture.ExecuteSuperuserAsync(
                "ALTER TABLE audit.audit_log DISABLE TRIGGER trg_audit_log_no_update_delete; " +
                "ALTER TABLE audit.audit_log DISABLE TRIGGER trg_audit_log_no_truncate;");
            await fixture.ExecuteSuperuserAsync(
                "UPDATE audit.audit_log SET metadata = '{\"tampered\":true}'::json " +
                "WHERE tenant_id = @tenantA AND sequence_no = 2;",
                ("tenantA", TenantA));
            await fixture.ExecuteSuperuserAsync(
                "DELETE FROM audit.audit_log WHERE tenant_id = @tenantB AND sequence_no = 2;",
                ("tenantB", TenantB));
            await fixture.ExecuteSuperuserAsync(
                "ALTER TABLE audit.audit_log ENABLE TRIGGER trg_audit_log_no_update_delete; " +
                "ALTER TABLE audit.audit_log ENABLE TRIGGER trg_audit_log_no_truncate;");

            AuditIntegrityResult resultA;
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["audit.read"])))
            {
                await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
                resultA = await AuditIntegrityVerifier.VerifyAsync(context);
            }
            AuditIntegrityResult resultB;
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["audit.read"])))
            {
                await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
                resultB = await AuditIntegrityVerifier.VerifyAsync(context);
            }
            Assert.False(resultA.IsValid);
            Assert.Equal(2, resultA.FailedSequence);
            Assert.NotEqual(resultA.Expected, resultA.Actual);
            Assert.False(resultB.IsValid);
            Assert.Equal(2, resultB.RecordCount);
            Assert.Equal(2, resultB.FailedSequence);
            output.WriteLine(
                "T05-S03 tamper metrics: metadataTamperFailedSequence=2 metadataTamperDetected=true " +
                "sequenceGapFailedSequence=2 sequenceGapDetected=true tenantBVisibleRows=2");
        });
    }

    [Fact]
    public async Task Append_only_permissions_and_triggers_reject_update_delete_truncate_for_all_roles()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membership, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var logs = await AppendAsync(accessor, TenantA, membership, [NewEntry(TenantA, 0, "OriginalAction")]);
            var auditId = logs[0].AuditId;
            var rejected = 0;
            foreach (var role in new[] { "cvna_app", "cvna_worker", "cvna_migrator", "postgres" })
            {
                var triggerExpected = role is "cvna_migrator" or "postgres";
                await ExpectRejectedAsync(role, "UPDATE audit.audit_log SET action = 'Tampered' WHERE audit_id = @id", auditId, triggerExpected);
                await ExpectRejectedAsync(role, "DELETE FROM audit.audit_log WHERE audit_id = @id", auditId, triggerExpected);
                await ExpectRejectedAsync(role, "TRUNCATE audit.audit_log", auditId, triggerExpected);
                rejected += 3;
            }
            Assert.Equal(12, rejected);
            Assert.Equal(
                "OriginalAction:1",
                await fixture.ScalarSuperuserAsync<string>(
                    "SELECT action || ':' || count(*)::text FROM audit.audit_log GROUP BY action"));
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membership, ["audit.read"])))
            {
                await using var context = new CloudVnaDbContext(CreateOptions("cvna_app"), accessor);
                var result = await AuditIntegrityVerifier.VerifyAsync(context);
                Assert.True(result.IsValid);
                Assert.Equal(1, result.RecordCount);
            }
            output.WriteLine(
                "T05-S03 reject metrics: rolesTested=4 operations=3 rejected=12 sqlState=42501 " +
                "appDeniedByPrivilege=true migratorAndSuperuserDeniedByTrigger=true " +
                "rowsAfterAttempts=1 actionUnchanged=true verifierValid=true");
        });
    }

    private async Task ExpectRejectedAsync(string role, string sql, Guid auditId, bool expectTriggerMessage)
    {
        await using var connection = await fixture.OpenAsync(role);
        await using (var setTenant = connection.CreateCommand())
        {
            setTenant.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
            setTenant.Parameters.AddWithValue("tenant", TenantA.ToString("D"));
            await setTenant.ExecuteNonQueryAsync();
        }
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("id", auditId);
        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal("42501", exception.SqlState);
        if (expectTriggerMessage)
        {
            Assert.Contains("只追加表", exception.Message);
        }
        output.WriteLine($"T05-S03 reject: role={role} sql={sql.Split(' ')[0]} sqlState={exception.SqlState} " +
            $"message={exception.MessageText}");
    }
}
