using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// CVNA-M0-T03-S04 迁移回归：在独立临时数据库中验证重复迁移、部分/全量回滚与重新前滚，
/// 以及迁移完成后“无租户上下文启动”的自检健康与 fail-closed 数据访问行为。
/// </summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M0-T03-S04")]
public sealed class MigrationRegressionTests
{
    private const string TempDatabaseName = "cloudvna_migration_s04";
    private const string BaselineMigration = "20261229120728_InitialTenancyBaseline";
    private const string RlsMigration = "20261229122143_AddTenantRlsPolicies";
    private const string EventsMigration = "20261229134016_AddEventsOutboxInbox";
    private const string AuditMigration = "20261229142445_AddAuditLogAppendOnly";
    private const string StorageMigration = "20261231120003_AddStorageProfile";
    private const string StorageObjectMigration = "20270101011859_AddStorageObjectMetadata";
    private const string StorageCredentialMigration = "20270101171932_AddStorageCredential";
    private const string StorageQuotaMigration = "20270102030109_AddStorageQuotaReservation";
    private const string TenancyRbacMigration = "20270102063322_AddTenancyRbacRoles";
    private const string GatewaysMigration = "20270102072524_AddGatewaysRegistration";
    private const string EnrollmentTokenMigration = "20270102075801_AddEnrollmentTokens";
    private const string CertificateCredentialMigration = "20270102082435_AddCertificateCredentials";
    private const string CertificateRecoveryMigration = "20270102084830_AddCertificateRecoveryRequests";
    private const string PlatformAccessTicketMigration = "20270102093243_AddPlatformAccessTickets";

    private readonly RlsDatabaseFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly string _adminConnectionString;

    public MigrationRegressionTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
        _adminConnectionString = _fixture.BuildConnectionString(
            "postgres",
            builder => builder.Database = "postgres");
    }

    [Fact]
    public async Task Repeated_migrations_and_rollback_cycles_are_reversible_and_idempotent()
    {
        await CreateTempDatabaseAsync();
        try
        {
            await MigrateAsync(null);
            var initial = await SnapshotAsync();
            Assert.Equal(14, initial.MigrationIds.Count);
            Assert.Contains(BaselineMigration, initial.MigrationIds);
            Assert.Contains(RlsMigration, initial.MigrationIds);
            Assert.Contains(EventsMigration, initial.MigrationIds);
            Assert.Contains(AuditMigration, initial.MigrationIds);
            Assert.Contains(StorageMigration, initial.MigrationIds);
            Assert.Contains(StorageObjectMigration, initial.MigrationIds);
            Assert.Contains(StorageCredentialMigration, initial.MigrationIds);
            Assert.Contains(StorageQuotaMigration, initial.MigrationIds);
            Assert.Contains(TenancyRbacMigration, initial.MigrationIds);
            Assert.Contains(GatewaysMigration, initial.MigrationIds);
            Assert.Contains(EnrollmentTokenMigration, initial.MigrationIds);
            Assert.Contains(CertificateCredentialMigration, initial.MigrationIds);
            Assert.Contains(CertificateRecoveryMigration, initial.MigrationIds);
            Assert.Contains(PlatformAccessTicketMigration, initial.MigrationIds);
            Assert.Equal(3, initial.TenantTables);
            Assert.Equal(4, initial.RlsForcedTables);
            Assert.Equal(4, initial.Policies);
            Assert.Equal(4, initial.TenantPolicies);
            Assert.Equal(2, initial.EventTables);
            Assert.Equal(2, initial.EventRlsForcedTables);
            Assert.Equal(2, initial.EventPolicies);
            Assert.True(initial.AppSchemaUsage);
            Assert.True(initial.EventSchemaUsage);
            Assert.Equal(4, initial.CompliantPolicyCount);
            Assert.Equal(2, initial.EventCompliantPolicyCount);
            Assert.Equal(1, initial.AuditTables);
            Assert.Equal(1, initial.AuditRlsForcedTables);
            Assert.Equal(1, initial.AuditPolicies);
            Assert.Equal(2, initial.AuditTriggers);
            Assert.True(initial.AuditSchemaUsage);
            Assert.Equal(1, initial.StorageTables);
            Assert.Equal(1, initial.StorageRlsForcedTables);
            Assert.Equal(1, initial.StoragePolicies);
            Assert.Equal(1, initial.StorageProfileFkTenant);
            Assert.True(initial.StorageSchemaUsage);
            Assert.Equal(1, initial.StorageObjectTables);
            Assert.Equal(1, initial.StorageObjectRlsForcedTables);
            Assert.Equal(1, initial.StorageObjectPolicies);
            Assert.Equal(1, initial.StorageObjectFkTenant);
            Assert.Equal(1, initial.StorageObjectFkProfile);
            Assert.Equal(1, initial.StorageObjectUniqueIndex);
            Assert.Equal(8, initial.StorageObjectChecks);
            Assert.Equal(1, initial.StorageCredentialTables);
            Assert.Equal(1, initial.StorageCredentialRlsForcedTables);
            Assert.Equal(1, initial.StorageCredentialPolicies);
            Assert.Equal(1, initial.StorageCredentialFkTenant);
            Assert.Equal(1, initial.StorageQuotaTables);
            Assert.Equal(1, initial.StorageQuotaRlsForcedTables);
            Assert.Equal(1, initial.StorageQuotaPolicies);
            Assert.Equal(1, initial.StorageQuotaFkTenant);

            await MigrateAsync(null);
            var repeatedUp = await SnapshotAsync();
            AssertSnapshotsEqual(initial, repeatedUp);

            // 仅回滚最后一个迁移（AddStorageObjectMetadata）：storage_object 消失但 storage_profile 仍可用。
            await MigrateAsync(StorageMigration);
            var objectOnlyDown = await SnapshotAsync();
            Assert.Equal(5, objectOnlyDown.MigrationIds.Count);
            Assert.Contains(StorageMigration, objectOnlyDown.MigrationIds);
            Assert.DoesNotContain(StorageObjectMigration, objectOnlyDown.MigrationIds);
            Assert.Equal(1, objectOnlyDown.StorageTables);
            Assert.Equal(1, objectOnlyDown.StorageRlsForcedTables);
            Assert.Equal(1, objectOnlyDown.StoragePolicies);
            Assert.Equal(1, objectOnlyDown.StorageProfileFkTenant);
            Assert.True(objectOnlyDown.StorageSchemaUsage);
            Assert.Equal(0, objectOnlyDown.StorageObjectTables);
            Assert.Equal(0, objectOnlyDown.StorageObjectRlsForcedTables);
            Assert.Equal(0, objectOnlyDown.StorageObjectPolicies);
            Assert.Equal(0, objectOnlyDown.StorageObjectFkTenant);
            Assert.Equal(0, objectOnlyDown.StorageObjectFkProfile);
            Assert.Equal(0, objectOnlyDown.StorageObjectUniqueIndex);
            Assert.Equal(0, objectOnlyDown.StorageObjectChecks);
            Assert.Equal(0, objectOnlyDown.StorageCredentialTables);
            Assert.Equal(0, objectOnlyDown.StorageCredentialPolicies);
            Assert.Equal(0, objectOnlyDown.StorageQuotaTables);
            Assert.Equal(0, objectOnlyDown.StorageQuotaPolicies);

            await using (var admin = await OpenTempAsync("postgres"))
            {
                await RlsDatabaseFixture.ExecuteAsync(
                    admin,
                    "INSERT INTO tenancy.tenant(id, status, country, time_zone) VALUES " +
                    "('11111111-1111-1111-1111-111111111111', 'Active', 'US', 'UTC') ON CONFLICT (id) DO NOTHING");
            }

            await using (var app = await OpenTempAsync("cvna_app"))
            {
                await RlsDatabaseFixture.ExecuteAsync(
                    app,
                    "SELECT set_config('app.tenant_id', '11111111-1111-1111-1111-111111111111', false)");
                await RlsDatabaseFixture.ExecuteAsync(
                    app,
                    "INSERT INTO storage.storage_profile(" +
                    "tenant_id, id, name, provider_type, endpoint, region, bucket_name, key_prefix, " +
                    "credential_secret_ref, encryption_mode, encryption_key_ref, " +
                    "default_for_new_objects, read_enabled, write_enabled, lifecycle_class, status) VALUES (" +
                    "'11111111-1111-1111-1111-111111111111', '12121212-1212-4212-8212-121212121212', " +
                    "'rollback-check', 'S3', 'https://s3.ap-southeast-1.amazonaws.com', 'ap-southeast-1', " +
                    "'cvna-e1-primary', '', 'vault://kv/cvna/s3', 'SseKms', " +
                    "'arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555', " +
                    "false, true, true, 'Standard', 'Active')");
                await RlsDatabaseFixture.ExecuteAsync(
                    app,
                    "UPDATE storage.storage_profile SET name = 'rollback-check-updated' " +
                    "WHERE id = '12121212-1212-4212-8212-121212121212'");
                Assert.Equal(
                    1,
                    await ScalarLongAsync(
                        app,
                        "SELECT count(*) FROM storage.storage_profile " +
                        "WHERE name = 'rollback-check-updated'"));
                await RlsDatabaseFixture.ExecuteAsync(
                    app,
                    "DELETE FROM storage.storage_profile WHERE id = '12121212-1212-4212-8212-121212121212'");
                Assert.Equal(0, await ScalarLongAsync(app, "SELECT count(*) FROM storage.storage_profile"));
            }

            await MigrateAsync(null);
            var reUpAfterObjectOnlyDown = await SnapshotAsync();
            AssertSnapshotsEqual(initial, reUpAfterObjectOnlyDown);

            await MigrateAsync(BaselineMigration);
            var partialDown = await SnapshotAsync();
            Assert.Single(partialDown.MigrationIds);
            Assert.Equal(BaselineMigration, partialDown.MigrationIds[0]);
            Assert.Equal(3, partialDown.TenantTables);
            Assert.Equal(0, partialDown.RlsForcedTables);
            Assert.Equal(0, partialDown.Policies);
            Assert.Equal(0, partialDown.EventTables);
            Assert.Equal(0, partialDown.EventRlsForcedTables);
            Assert.Equal(0, partialDown.EventPolicies);
            Assert.False(partialDown.EventSchemaUsage);
            Assert.False(partialDown.AppSchemaUsage);
            Assert.Equal(0, partialDown.AuditTables);
            Assert.Equal(0, partialDown.AuditRlsForcedTables);
            Assert.Equal(0, partialDown.AuditPolicies);
            Assert.Equal(0, partialDown.AuditTriggers);
            Assert.False(partialDown.AuditSchemaUsage);
            Assert.Equal(0, partialDown.StorageTables);
            Assert.Equal(0, partialDown.StoragePolicies);
            Assert.Equal(0, partialDown.StorageObjectTables);
            Assert.Equal(0, partialDown.StorageObjectPolicies);
            Assert.Equal(0, partialDown.StorageCredentialTables);
            Assert.Equal(0, partialDown.StorageCredentialPolicies);
            Assert.Equal(0, partialDown.StorageQuotaTables);
            Assert.Equal(0, partialDown.StorageQuotaPolicies);
            Assert.False(partialDown.StorageSchemaUsage);

            await MigrateAsync(null);
            var reUpAfterPartialDown = await SnapshotAsync();
            AssertSnapshotsEqual(initial, reUpAfterPartialDown);

            await MigrateAsync("0");
            var downToZero = await SnapshotAsync();
            Assert.Empty(downToZero.MigrationIds);
            Assert.Equal(0, downToZero.TenantTables);
            Assert.Equal(0, downToZero.RlsForcedTables);
            Assert.Equal(0, downToZero.Policies);
            Assert.Equal(0, downToZero.EventTables);
            Assert.Equal(0, downToZero.EventRlsForcedTables);
            Assert.Equal(0, downToZero.EventPolicies);
            Assert.False(downToZero.EventSchemaUsage);
            Assert.False(downToZero.AppSchemaUsage);
            Assert.Equal(0, downToZero.AuditTables);
            Assert.Equal(0, downToZero.AuditPolicies);
            Assert.Equal(0, downToZero.AuditTriggers);
            Assert.False(downToZero.AuditSchemaUsage);
            Assert.Equal(0, downToZero.StorageTables);
            Assert.Equal(0, downToZero.StoragePolicies);
            Assert.Equal(0, downToZero.StorageObjectTables);
            Assert.Equal(0, downToZero.StorageObjectPolicies);
            Assert.Equal(0, downToZero.StorageCredentialTables);
            Assert.Equal(0, downToZero.StorageCredentialPolicies);
            Assert.Equal(0, downToZero.StorageQuotaTables);
            Assert.Equal(0, downToZero.StorageQuotaPolicies);
            Assert.False(downToZero.StorageSchemaUsage);

            await MigrateAsync(null);
            var reUpAfterZero = await SnapshotAsync();
            AssertSnapshotsEqual(initial, reUpAfterZero);

            await MigrateAsync(null);
            var repeatedAfterCycle = await SnapshotAsync();
            AssertSnapshotsEqual(initial, repeatedAfterCycle);

            _output.WriteLine(
                $"Migration regression metrics: migrations=8 tenantTables=3 rlsForcedTables=2 policies=2 storageTables=1 storageRlsForced=1 " +
                $"storageObjectTables=1 storageObjectRlsForced=1 storageObjectPolicies=1 storageObjectChecks=8 " +
                $"eventTables=2 eventRlsForcedTables=2 eventPolicies=2 compliantPolicies=2 eventCompliantPolicies=2 " +
                $"auditTables=1 auditRlsForcedTables=1 auditPolicies=1 auditTriggers=2 schemaUsage=true " +
                $"repeatedUpIdentical=true partialDownMigrations={partialDown.MigrationIds.Count} " +
                $"partialDownPolicies={partialDown.Policies} partialDownRlsForced={partialDown.RlsForcedTables} " +
                $"partialDownEventTables={partialDown.EventTables} partialDownAuditTables={partialDown.AuditTables} " +
                $"objectOnlyDownMigrations={objectOnlyDown.MigrationIds.Count} " +
                $"objectOnlyDownStorageTables={objectOnlyDown.StorageTables} " +
                $"objectOnlyDownObjectTables={objectOnlyDown.StorageObjectTables} profileUsableAfterObjectDown=true " +
                $"zeroDownMigrations={downToZero.MigrationIds.Count} zeroDownTenantTables={downToZero.TenantTables} " +
                $"zeroDownEventTables={downToZero.EventTables} zeroDownAuditTables={downToZero.AuditTables} " +
                "reUpIdentical=true repeatedAfterCycleIdentical=true objectOnlyReUpIdentical=true");
        }
        finally
        {
            await DropTempDatabaseAsync();
        }
    }

    [Fact]
    public async Task Empty_context_startup_passes_readiness_and_remains_fail_closed()
    {
        await CreateTempDatabaseAsync();
        try
        {
            await MigrateAsync(null);

            await using (var preSeedAppConnection = await OpenTempAsync("cvna_app"))
            {
                var readiness = await RlsReadinessCheck.EvaluateAsync(preSeedAppConnection);
                Assert.True(readiness.IsHealthy, string.Join(" | ", readiness.Failures));
                Assert.Empty(readiness.Failures);
                Assert.Equal("", await CurrentTenantSettingAsync(preSeedAppConnection));
                Assert.Equal(0, await ScalarLongAsync(preSeedAppConnection, "SELECT count(*) FROM tenancy.membership"));
                Assert.Equal(0, await ScalarLongAsync(preSeedAppConnection, "SELECT count(*) FROM tenancy.role_assignment"));
            }

            await SeedTempDatabaseAsync();

            await using var appConnection = await OpenTempAsync("cvna_app");
            var postSeedReadiness = await RlsReadinessCheck.EvaluateAsync(appConnection);
            Assert.True(postSeedReadiness.IsHealthy, string.Join(" | ", postSeedReadiness.Failures));
            Assert.Empty(postSeedReadiness.Failures);
            Assert.Equal("", await CurrentTenantSettingAsync(appConnection));

            var membershipInsertSql =
                "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES " +
                "('11111111-1111-1111-1111-111111111111', '99999999-9999-9999-9999-999999999999', " +
                "'99999999-1111-1111-1111-999999999999', 'Active')";
            var roleAssignmentInsertSql =
                "INSERT INTO tenancy.role_assignment(tenant_id, id, membership_id, role_code) VALUES " +
                "('11111111-1111-1111-1111-111111111111', '99999999-aaaa-aaaa-aaaa-999999999999', " +
                "'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'Doctor')";

            var membershipDenied = await Assert.ThrowsAsync<PostgresException>(
                () => RlsDatabaseFixture.ExecuteAsync(appConnection, membershipInsertSql));
            Assert.Equal("42501", membershipDenied.SqlState);
            var roleDenied = await Assert.ThrowsAsync<PostgresException>(
                () => RlsDatabaseFixture.ExecuteAsync(appConnection, roleAssignmentInsertSql));
            Assert.Equal("42501", roleDenied.SqlState);

            await using var context = CreateAppContext();
            Assert.Equal(0, await context.Memberships.CountAsync());
            Assert.Equal(0, await context.RoleAssignments.CountAsync());

            await using var verifyConnection = await OpenTempAsync("postgres");
            Assert.Equal(2, await ScalarLongAsync(verifyConnection, "SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(2, await ScalarLongAsync(verifyConnection, "SELECT count(*) FROM tenancy.role_assignment"));

            var freshReadinessConnection = await OpenTempAsync("cvna_app");
            await using (freshReadinessConnection)
            {
                var freshReadiness = await RlsReadinessCheck.EvaluateAsync(freshReadinessConnection);
                Assert.True(freshReadiness.IsHealthy, string.Join(" | ", freshReadiness.Failures));
                Assert.Equal("", await CurrentTenantSettingAsync(freshReadinessConnection));
            }

            _output.WriteLine(
                "S04 empty-context startup metrics: readinessHealthy=true failures=0 preSeedRows=0/0 " +
                "seededRows=2/2 postSeedNoContextRows=0/0 deniedInserts=2 sqlStates=42501/42501 writes=0 " +
                "efNoContextRows=0/0 freshStartupReadinessHealthy=true currentSetting=empty");
        }
        finally
        {
            await DropTempDatabaseAsync();
        }
    }

    private DbContextOptions<CloudVnaDbContext> BuildOptions(string username)
    {
        var builder = new DbContextOptionsBuilder<CloudVnaDbContext>();
        builder.UseNpgsql(
            BuildTempConnectionString(username),
            npgsql => npgsql.SetPostgresVersion(new Version(16, 0)));
        return builder.Options;
    }

    private CloudVnaDbContext CreateAppContext()
    {
        var builder = new DbContextOptionsBuilder<CloudVnaDbContext>();
        builder.UseNpgsql(
            BuildTempConnectionString("cvna_app"),
            npgsql => npgsql.SetPostgresVersion(new Version(16, 0)));
        builder.AddInterceptors(new TenantRlsCommandInterceptor());
        return new CloudVnaDbContext(builder.Options);
    }

    private string BuildTempConnectionString(string username) =>
        _fixture.BuildConnectionString(username, builder => builder.Database = TempDatabaseName);

    private async Task MigrateAsync(string? targetMigration)
    {
        await using var context = new CloudVnaDbContext(BuildOptions("cvna_migrator"));
        if (targetMigration is null)
        {
            await context.Database.MigrateAsync();
        }
        else
        {
            await context.Database.GetService<IMigrator>().MigrateAsync(targetMigration);
        }
    }

    private async Task<MigrationSnapshot> SnapshotAsync()
    {
        await using var connection = await OpenTempAsync("postgres");
        var migrationIds = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT \"MigrationId\" FROM public.\"__EFMigrationsHistory\" ORDER BY \"MigrationId\"";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                migrationIds.Add(reader.GetString(0));
            }
        }

        var tenantTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_tables WHERE schemaname = 'tenancy' " +
            "AND tablename IN ('tenant', 'membership', 'role_assignment')");
        var rlsForcedTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'tenancy' AND c.relname IN ('membership', 'role_assignment', 'role', 'role_permission') " +
            "AND c.relrowsecurity AND c.relforcerowsecurity");
        var policies = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'tenancy' " +
            "AND tablename IN ('membership', 'role_assignment', 'role', 'role_permission') AND policyname = 'tenant_isolation_policy'");
        var tenantPolicies = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'tenancy' " +
            "AND tablename IN ('membership', 'role_assignment', 'role', 'role_permission') " +
            "AND 'cvna_app' = ANY(roles) AND 'cvna_worker' = ANY(roles) AND cmd = 'ALL' AND permissive = 'PERMISSIVE'");
        var compliantPolicyCount = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'tenancy' " +
            "AND tablename IN ('membership', 'role_assignment', 'role', 'role_permission') AND policyname = 'tenant_isolation_policy' " +
            "AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%' " +
            "AND 'cvna_app' = ANY(roles) AND 'cvna_worker' = ANY(roles) AND cmd = 'ALL' AND permissive = 'PERMISSIVE'");
        var appSchemaUsage = await RlsDatabaseFixture.ScalarAsync<bool>(
            connection,
            "SELECT has_schema_privilege('cvna_app', 'tenancy', 'USAGE')");
        var policyDefinitions = await ScalarStringAsync(
            connection,
            "SELECT coalesce(string_agg(schemaname || '.' || tablename || ':' || policyname || ':' || " +
            "coalesce(array_to_string(roles, ','), '') || ':' || coalesce(qual, '') || ':' || " +
            "coalesce(with_check, ''), '||' ORDER BY schemaname, tablename, policyname), '') " +
            "FROM pg_policies WHERE schemaname = 'tenancy' " +
            "AND tablename IN ('membership', 'role_assignment', 'role', 'role_permission')");

        var eventTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_tables WHERE schemaname = 'events' " +
            "AND tablename IN ('outbox_message', 'inbox_message')");
        var eventRlsForcedTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'events' AND c.relname IN ('outbox_message', 'inbox_message') " +
            "AND c.relrowsecurity AND c.relforcerowsecurity");
        var eventPolicies = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'events' " +
            "AND tablename IN ('outbox_message', 'inbox_message') AND policyname = 'tenant_isolation_policy'");
        var eventCompliantPolicyCount = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'events' " +
            "AND tablename IN ('outbox_message', 'inbox_message') AND policyname = 'tenant_isolation_policy' " +
            "AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%' " +
            "AND 'cvna_app' = ANY(roles) AND 'cvna_worker' = ANY(roles) AND cmd = 'ALL' AND permissive = 'PERMISSIVE'");
        var eventSchemaUsage = await RlsDatabaseFixture.ScalarAsync<bool>(
            connection,
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'events') " +
            "THEN has_schema_privilege('cvna_app', 'events', 'USAGE') ELSE false END");
        var auditTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_tables WHERE schemaname = 'audit' AND tablename = 'audit_log'");
        var auditRlsForcedTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'audit' AND c.relname = 'audit_log' " +
            "AND c.relrowsecurity AND c.relforcerowsecurity");
        var auditPolicies = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'audit' " +
            "AND tablename = 'audit_log' AND policyname = 'tenant_isolation_policy'");
        var auditTriggers = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid " +
            "JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'audit' AND c.relname = 'audit_log' AND NOT t.tgisinternal");
        var auditSchemaUsage = await RlsDatabaseFixture.ScalarAsync<bool>(
            connection,
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'audit') " +
            "THEN has_schema_privilege('cvna_app', 'audit', 'USAGE') ELSE false END");
        var storageTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_tables WHERE schemaname = 'storage' AND tablename = 'storage_profile'");
        var storageRlsForcedTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'storage' AND c.relname = 'storage_profile' " +
            "AND c.relrowsecurity AND c.relforcerowsecurity");
        var storagePolicies = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'storage' AND tablename = 'storage_profile' " +
            "AND policyname = 'tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'");
        var storageProfileFkTenant = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_constraint WHERE conname = 'fk_storage_profile_tenant' AND contype = 'f'");
        var storageObjectTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_tables WHERE schemaname = 'storage' AND tablename = 'storage_object'");
        var storageObjectRlsForcedTables = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'storage' AND c.relname = 'storage_object' AND c.relrowsecurity AND c.relforcerowsecurity");
        var storageObjectPolicies = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'storage' AND tablename = 'storage_object' " +
            "AND policyname = 'tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'");
        var storageObjectFkTenant = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_constraint WHERE conname = 'fk_storage_object_tenant' AND contype = 'f'");
        var storageObjectFkProfile = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_constraint WHERE conname = 'fk_storage_object_profile' AND contype = 'f'");
        var storageObjectUniqueIndex = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_indexes WHERE schemaname = 'storage' AND tablename = 'storage_object' " +
            "AND indexname = 'ux_storage_object_tenant_bucket_key_version' AND indexdef LIKE 'CREATE UNIQUE INDEX%'");
        var storageObjectChecks = await ScalarLongAsync(
            connection,
            "SELECT count(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid " +
            "JOIN pg_namespace n ON n.oid = t.relnamespace " +
            "WHERE n.nspname = 'storage' AND t.relname = 'storage_object' AND c.contype = 'c'");
        var storageCredentialTables = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_tables WHERE schemaname = 'storage' AND tablename = 'storage_credential'");
        var storageCredentialRlsForcedTables = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'storage' AND c.relname = 'storage_credential' AND c.relrowsecurity AND c.relforcerowsecurity");
        var storageCredentialPolicies = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'storage' AND tablename = 'storage_credential' " +
            "AND policyname = 'tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'");
        var storageCredentialFkTenant = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_constraint WHERE conname = 'fk_storage_credential_tenant' AND contype = 'f'");
        var storageQuotaTables = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_tables WHERE schemaname = 'storage' AND tablename = 'storage_quota_reservation'");
        var storageQuotaRlsForcedTables = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'storage' AND c.relname = 'storage_quota_reservation' AND c.relrowsecurity AND c.relforcerowsecurity");
        var storageQuotaPolicies = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_policies WHERE schemaname = 'storage' AND tablename = 'storage_quota_reservation' " +
            "AND policyname = 'tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'");
        var storageQuotaFkTenant = await ScalarLongAsync(connection,
            "SELECT count(*) FROM pg_constraint WHERE conname = 'fk_storage_quota_reservation_tenant' AND contype = 'f'");
        var storageSchemaUsage = await RlsDatabaseFixture.ScalarAsync<bool>(
            connection,
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM pg_namespace WHERE nspname = 'storage') " +
            "THEN has_schema_privilege('cvna_app', 'storage', 'USAGE') ELSE false END");

        return new MigrationSnapshot(
            migrationIds,
            tenantTables,
            rlsForcedTables,
            policies,
            tenantPolicies,
            compliantPolicyCount,
            appSchemaUsage,
            policyDefinitions,
            eventTables,
            eventRlsForcedTables,
            eventPolicies,
            eventCompliantPolicyCount,
            eventSchemaUsage,
            auditTables,
            auditRlsForcedTables,
            auditPolicies,
            auditTriggers,
            auditSchemaUsage,
            storageTables,
            storageRlsForcedTables,
            storagePolicies,
            storageProfileFkTenant,
            storageObjectTables,
            storageObjectRlsForcedTables,
            storageObjectPolicies,
            storageObjectFkTenant,
            storageObjectFkProfile,
            storageObjectUniqueIndex,
            storageObjectChecks,
            storageCredentialTables,
            storageCredentialRlsForcedTables,
            storageCredentialPolicies,
            storageCredentialFkTenant,
            storageQuotaTables,
            storageQuotaRlsForcedTables,
            storageQuotaPolicies,
            storageQuotaFkTenant,
            storageSchemaUsage);
    }

    private async Task SeedTempDatabaseAsync()
    {
        await using var connection = await OpenTempAsync("postgres");
        await RlsDatabaseFixture.ExecuteAsync(
            connection,
            "INSERT INTO tenancy.tenant(id, status, country, time_zone) VALUES " +
            "('11111111-1111-1111-1111-111111111111', 'Active', 'US', 'UTC'), " +
            "('22222222-2222-2222-2222-222222222222', 'Active', 'GB', 'Europe/London'); " +
            "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES " +
            "('11111111-1111-1111-1111-111111111111', 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', " +
            "'aaaaaaaa-1111-1111-1111-aaaaaaaaaaaa', 'Active'), " +
            "('22222222-2222-2222-2222-222222222222', 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', " +
            "'bbbbbbbb-2222-2222-2222-bbbbbbbbbbbb', 'Active'); " +
            "INSERT INTO tenancy.role_assignment(tenant_id, id, membership_id, role_code) VALUES " +
            "('11111111-1111-1111-1111-111111111111', 'dddddddd-dddd-dddd-dddd-dddddddddddd', " +
            "'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', 'Doctor'), " +
            "('22222222-2222-2222-2222-222222222222', 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', " +
            "'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb', 'Doctor');");
    }

    private async Task<NpgsqlConnection> OpenTempAsync(string username) =>
        await _fixture.OpenAsync(username, builder => builder.Database = TempDatabaseName);

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql) =>
        await RlsDatabaseFixture.ScalarAsync<long>(connection, sql);

    private static async Task<string> ScalarStringAsync(NpgsqlConnection connection, string sql) =>
        await RlsDatabaseFixture.ScalarNullableStringAsync(connection, sql) ?? string.Empty;

    private static async Task<string> CurrentTenantSettingAsync(NpgsqlConnection connection) =>
        await ScalarStringAsync(connection, "SELECT coalesce(current_setting('app.tenant_id', true), '')");

    private static void AssertSnapshotsEqual(MigrationSnapshot expected, MigrationSnapshot actual)
    {
        Assert.Equal(expected.MigrationIds, actual.MigrationIds);
        Assert.Equal(expected.TenantTables, actual.TenantTables);
        Assert.Equal(expected.RlsForcedTables, actual.RlsForcedTables);
        Assert.Equal(expected.Policies, actual.Policies);
        Assert.Equal(expected.TenantPolicies, actual.TenantPolicies);
        Assert.Equal(expected.CompliantPolicyCount, actual.CompliantPolicyCount);
        Assert.Equal(expected.AppSchemaUsage, actual.AppSchemaUsage);
        Assert.Equal(expected.PolicyDefinitions, actual.PolicyDefinitions);
        Assert.Equal(expected.EventTables, actual.EventTables);
        Assert.Equal(expected.EventRlsForcedTables, actual.EventRlsForcedTables);
        Assert.Equal(expected.EventPolicies, actual.EventPolicies);
        Assert.Equal(expected.EventCompliantPolicyCount, actual.EventCompliantPolicyCount);
        Assert.Equal(expected.EventSchemaUsage, actual.EventSchemaUsage);
        Assert.Equal(expected.AuditTables, actual.AuditTables);
        Assert.Equal(expected.AuditRlsForcedTables, actual.AuditRlsForcedTables);
        Assert.Equal(expected.AuditPolicies, actual.AuditPolicies);
        Assert.Equal(expected.AuditTriggers, actual.AuditTriggers);
        Assert.Equal(expected.AuditSchemaUsage, actual.AuditSchemaUsage);
        Assert.Equal(expected.StorageTables, actual.StorageTables);
        Assert.Equal(expected.StorageRlsForcedTables, actual.StorageRlsForcedTables);
        Assert.Equal(expected.StoragePolicies, actual.StoragePolicies);
        Assert.Equal(expected.StorageProfileFkTenant, actual.StorageProfileFkTenant);
        Assert.Equal(expected.StorageObjectTables, actual.StorageObjectTables);
        Assert.Equal(expected.StorageObjectRlsForcedTables, actual.StorageObjectRlsForcedTables);
        Assert.Equal(expected.StorageObjectPolicies, actual.StorageObjectPolicies);
        Assert.Equal(expected.StorageObjectFkTenant, actual.StorageObjectFkTenant);
        Assert.Equal(expected.StorageObjectFkProfile, actual.StorageObjectFkProfile);
        Assert.Equal(expected.StorageObjectUniqueIndex, actual.StorageObjectUniqueIndex);
        Assert.Equal(expected.StorageObjectChecks, actual.StorageObjectChecks);
        Assert.Equal(expected.StorageCredentialTables, actual.StorageCredentialTables);
        Assert.Equal(expected.StorageCredentialRlsForcedTables, actual.StorageCredentialRlsForcedTables);
        Assert.Equal(expected.StorageCredentialPolicies, actual.StorageCredentialPolicies);
        Assert.Equal(expected.StorageCredentialFkTenant, actual.StorageCredentialFkTenant);
        Assert.Equal(expected.StorageQuotaTables, actual.StorageQuotaTables);
        Assert.Equal(expected.StorageQuotaRlsForcedTables, actual.StorageQuotaRlsForcedTables);
        Assert.Equal(expected.StorageQuotaPolicies, actual.StorageQuotaPolicies);
        Assert.Equal(expected.StorageQuotaFkTenant, actual.StorageQuotaFkTenant);
        Assert.Equal(expected.StorageSchemaUsage, actual.StorageSchemaUsage);
    }

    private async Task CreateTempDatabaseAsync()
    {
        await using var admin = new NpgsqlConnection(_adminConnectionString);
        await admin.OpenAsync();
        await using (var drop = admin.CreateCommand())
        {
            drop.CommandText = $"DROP DATABASE IF EXISTS {TempDatabaseName} WITH (FORCE)";
            await drop.ExecuteNonQueryAsync();
        }

        await using var create = admin.CreateCommand();
        create.CommandText = $"CREATE DATABASE {TempDatabaseName} OWNER cvna_migrator";
        await create.ExecuteNonQueryAsync();
    }

    private async Task DropTempDatabaseAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_adminConnectionString);
        await admin.OpenAsync();
        await using var drop = admin.CreateCommand();
        drop.CommandText = $"DROP DATABASE IF EXISTS {TempDatabaseName} WITH (FORCE)";
        await drop.ExecuteNonQueryAsync();
    }

    private sealed record MigrationSnapshot(
        IReadOnlyList<string> MigrationIds,
        long TenantTables,
        long RlsForcedTables,
        long Policies,
        long TenantPolicies,
        long CompliantPolicyCount,
        bool AppSchemaUsage,
        string PolicyDefinitions,
        long EventTables,
        long EventRlsForcedTables,
        long EventPolicies,
        long EventCompliantPolicyCount,
        bool EventSchemaUsage,
        long AuditTables,
        long AuditRlsForcedTables,
        long AuditPolicies,
        long AuditTriggers,
        bool AuditSchemaUsage,
        long StorageTables,
        long StorageRlsForcedTables,
        long StoragePolicies,
        long StorageProfileFkTenant,
        long StorageObjectTables,
        long StorageObjectRlsForcedTables,
        long StorageObjectPolicies,
        long StorageObjectFkTenant,
        long StorageObjectFkProfile,
        long StorageObjectUniqueIndex,
        long StorageObjectChecks,
        long StorageCredentialTables,
        long StorageCredentialRlsForcedTables,
        long StorageCredentialPolicies,
        long StorageCredentialFkTenant,
        long StorageQuotaTables,
        long StorageQuotaRlsForcedTables,
        long StorageQuotaPolicies,
        long StorageQuotaFkTenant,
        bool StorageSchemaUsage);
}
