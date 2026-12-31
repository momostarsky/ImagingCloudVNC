using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M1-T01-S02：StorageProfile 迁移、租户 RLS 与全局过滤器验证。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T01-S02")]
public sealed class StorageProfileRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private DbContextOptions<CloudVnaDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(fixture.BuildConnectionString("cvna_app"), npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    [Fact]
    public async Task Migration_creates_storage_profile_constraints_rls_and_indexes()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var columns = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'storage' AND table_name = 'storage_profile'");
            var fk = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_constraint WHERE conname = 'fk_storage_profile_tenant' AND contype = 'f'");
            var checks = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid JOIN pg_namespace n ON n.oid = t.relnamespace " +
                "WHERE n.nspname = 'storage' AND t.relname = 'storage_profile' AND c.contype = 'c'");
            var rls = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                "WHERE n.nspname = 'storage' AND c.relname = 'storage_profile' AND c.relrowsecurity AND c.relforcerowsecurity");
            var policy = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_policies WHERE schemaname = 'storage' AND tablename = 'storage_profile' " +
                "AND policyname = 'tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%' " +
                "AND 'cvna_app' = ANY(roles) AND 'cvna_worker' = ANY(roles) AND cmd = 'ALL'");
            var schemaUsage = await fixture.ScalarSuperuserAsync<bool>(
                "SELECT has_schema_privilege('cvna_app', 'storage', 'USAGE')");
            var uniqueIndexes = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_indexes WHERE schemaname = 'storage' AND tablename = 'storage_profile' " +
                "AND indexname IN ('ux_storage_profile_tenant_name', 'ux_storage_profile_tenant_default_active')");
            var statusIndex = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM pg_indexes WHERE schemaname = 'storage' AND tablename = 'storage_profile' " +
                "AND indexname = 'ix_storage_profile_tenant_status'");
            var forbiddenColumns = await fixture.ScalarSuperuserAsync<long>(
                "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'storage' AND table_name = 'storage_profile' " +
                "AND lower(column_name) IN ('access_key','access_key_id','secret_key','secret_access_key','password','session_token'," +
                "'credential_json','credential_blob','encryption_key','plaintext_key','kms_plaintext')");

            Assert.Equal(18, columns);
            Assert.Equal(1, fk);
            Assert.Equal(8, checks);
            Assert.Equal(1, rls);
            Assert.Equal(1, policy);
            Assert.True(schemaUsage);
            Assert.Equal(2, uniqueIndexes);
            Assert.Equal(1, statusIndex);
            Assert.Equal(0, forbiddenColumns);
            output.WriteLine($"S02 migration metrics: columns={columns} fk={fk} checks={checks} rls={rls} policy={policy} " +
                $"schemaUsage={schemaUsage} uniqueIndexes={uniqueIndexes} statusIndex={statusIndex} forbiddenColumns={forbiddenColumns}");
        });
    }

    [Fact]
    public async Task Ef_query_filter_and_rls_isolate_profiles_by_tenant()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var (membershipB, _) = await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var profileA = StorageProfile.Create(TenantA, Guid.NewGuid(), "primary", StorageProviderType.S3,
                "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-e1-primary", "hospital-a/prod/",
                "vault://kv/cvna/tenants/a/s3", StorageEncryptionMode.SseKms,
                "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
                true, true, true, StorageLifecycleClass.Standard);
            var profileB = StorageProfile.Create(TenantB, Guid.NewGuid(), "primary", StorageProviderType.S3,
                "https://s3.eu-west-2.amazonaws.com", "eu-west-2", "cvna-e1-secondary", "hospital-b/prod/",
                "vault://kv/cvna/tenants/b/s3", StorageEncryptionMode.EnvelopeAesGcm, "alias/cvna-b-kek",
                true, true, true, StorageLifecycleClass.InfrequentAccess, 1024, 10);

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var contextA = new CloudVnaDbContext(CreateOptions(), accessor);
                contextA.StorageProfiles.Add(profileA);
                await contextA.SaveChangesAsync();
            }
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["storage.admin"])))
            {
                await using var contextB = new CloudVnaDbContext(CreateOptions(), accessor);
                contextB.StorageProfiles.Add(profileB);
                await contextB.SaveChangesAsync();
            }

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.read"])))
            {
                await using var contextA = new CloudVnaDbContext(CreateOptions(), accessor);
                await using var tx = await contextA.Database.BeginTransactionAsync();
                var visible = await contextA.StorageProfiles.ToListAsync();
                await tx.CommitAsync();
                Assert.Single(visible);
                Assert.Equal(profileA.Id, visible[0].Id);
                Assert.Equal(TenantA, visible[0].TenantId);
            }
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["storage.read"])))
            {
                await using var contextB = new CloudVnaDbContext(CreateOptions(), accessor);
                await using var tx = await contextB.Database.BeginTransactionAsync();
                var visible = await contextB.StorageProfiles.ToListAsync();
                await tx.CommitAsync();
                Assert.Single(visible);
                Assert.Equal(profileB.Id, visible[0].Id);
                Assert.Equal(TenantB, visible[0].TenantId);
            }
            await using (var noContext = new CloudVnaDbContext(CreateOptions()))
            {
                Assert.Empty(await noContext.StorageProfiles.ToListAsync());
            }
            await using (var raw = await fixture.OpenAsync("cvna_app"))
            {
                Assert.Equal(0, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_profile"));
                await SetTenantAsync(raw, TenantA);
                Assert.Equal(1, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_profile"));
                await SetTenantAsync(raw, TenantB);
                Assert.Equal(1, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_profile"));
            }
            output.WriteLine("S02 EF filter metrics: tenantA=1 tenantB=1 noContext=0 noSetting=0 tenantAraw=1 tenantBraw=1");
        });
    }

    [Fact]
    public async Task Rls_denies_cross_tenant_insert_and_db_constraints_enforce_default_and_uniqueness()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            await using var raw = await fixture.OpenAsync("cvna_app");
            await SetTenantAsync(raw, TenantA);

            var crossTenantDenied = false;
            try
            {
                await InsertProfileAsync(raw, TenantB, Guid.NewGuid(), "cross-tenant");
            }
            catch (PostgresException ex) when (ex.SqlState == "42501")
            {
                crossTenantDenied = true;
            }

            await InsertProfileAsync(raw, TenantA, Guid.NewGuid(), "primary", defaultForNewObjects: true);
            var duplicateDefaultRejected = false;
            try
            {
                await InsertProfileAsync(raw, TenantA, Guid.NewGuid(), "secondary", defaultForNewObjects: true);
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                duplicateDefaultRejected = true;
            }

            var duplicateNameRejected = false;
            try
            {
                await InsertProfileAsync(raw, TenantA, Guid.NewGuid(), "primary");
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                duplicateNameRejected = true;
            }

            await SetTenantAsync(raw, TenantB);
            await InsertProfileAsync(raw, TenantB, Guid.NewGuid(), "primary");
            var tenantBRows = await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_profile");

            Assert.True(crossTenantDenied);
            Assert.True(duplicateDefaultRejected);
            Assert.True(duplicateNameRejected);
            Assert.Equal(1, tenantBRows);
            output.WriteLine($"S02 RLS constraint metrics: crossTenantSqlState=42501 duplicateDefaultSqlState=23505 " +
                $"duplicateNameSqlState=23505 tenantBNameReuseAllowed=true rowsVisibleToB={tenantBRows}");
        });
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InsertProfileAsync(
        NpgsqlConnection connection, Guid tenantId, Guid id, string name, bool defaultForNewObjects = false)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO storage.storage_profile(
                tenant_id, id, name, provider_type, endpoint, region, bucket_name, key_prefix,
                credential_secret_ref, encryption_mode, encryption_key_ref,
                default_for_new_objects, read_enabled, write_enabled, lifecycle_class, status)
            VALUES (@tenant_id, @id, @name, 'S3', 'https://s3.ap-southeast-1.amazonaws.com', 'ap-southeast-1',
                'cvna-e1-primary', 'hospital-a/prod/', 'vault://kv/cvna/s3', 'SseKms', 'alias/cvna-kek',
                @default_for_new_objects, true, true, 'Standard', 'Active')
            """;
        command.Parameters.AddWithValue("tenant_id", tenantId);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("default_for_new_objects", defaultForNewObjects);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
