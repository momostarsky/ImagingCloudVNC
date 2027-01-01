using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M1-T04-S01：StorageObject 哈希/版本/ETag 元数据持久化、读取路径与 RLS/复合外键验证。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T04-S01")]
public sealed class StorageObjectMetadataRlsTests(RlsDatabaseFixture fixture)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProfileIdA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid ProfileIdB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");
    private static readonly Guid ObjectIdA = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid ObjectIdB = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
    private static readonly DateTimeOffset CreatedAt = new(2027, 1, 1, 0, 30, 15, TimeSpan.Zero);

    // SHA-256("") 与 SHA-256("abc") 的标准测试向量。
    private const string Sha256Empty =
        "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string Sha256Abc =
        "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    private const string Sha256EmptyBase64 = "47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU=";
    private const string KmsKeyId =
        "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";
    private const string ETagA = "9bb58f26192e4ba00f01e2e7b136bbd8-3";
    private const string ETagB = "d41d8cd98f00b204e9800998ecf8427e";
    private const string VersionA =
        "3/L4kqtJlcpXroDTDmJ+rmSpXd3dIbrHY+MTRCxf3vjVBH40Nr8X8gdRQBpUMLUo";
    private const string VersionB = "internal-fixed-v1";
    private const string ValidNonce = "AAECAwQFBgcICQoL";
    private const string ValidTag = "AAECAwQFBgcICQoLDA0ODw==";

    private DbContextOptions<CloudVnaDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(fixture.BuildConnectionString("cvna_app"), npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    [Fact]
    public async Task Migration_creates_storage_object_metadata_schema_rls_and_composite_profile_fk()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await using var postgres = await fixture.OpenAsync("postgres");

            var columns = await ScalarStringAsync(
                postgres,
                "SELECT string_agg(column_name, ',' ORDER BY ordinal_position) " +
                "FROM information_schema.columns WHERE table_schema = 'storage' AND table_name = 'storage_object'");
            Assert.Equal(
                "tenant_id,id,storage_profile_id,bucket,object_key,object_version_id,byte_size,sha256,etag," +
                "encryption_mode,key_id,alg_version,nonce,tag,created_at",
                columns);

            Assert.Equal(15, await ScalarLongAsync(
                postgres,
                "SELECT count(*) FROM information_schema.columns " +
                "WHERE table_schema = 'storage' AND table_name = 'storage_object'"));
            Assert.Equal(8, await ScalarLongAsync(
                postgres,
                "SELECT count(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid " +
                "JOIN pg_namespace n ON n.oid = t.relnamespace " +
                "WHERE n.nspname = 'storage' AND t.relname = 'storage_object' AND c.contype = 'c'"));
            Assert.Equal(1, await ScalarLongAsync(
                postgres,
                "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                "WHERE n.nspname = 'storage' AND c.relname = 'storage_object' AND c.relrowsecurity AND c.relforcerowsecurity"));
            Assert.Equal(1, await ScalarLongAsync(
                postgres,
                "SELECT count(*) FROM pg_policies WHERE schemaname = 'storage' AND tablename = 'storage_object' " +
                "AND policyname = 'tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' " +
                "AND with_check LIKE '%app.tenant_id%'"));
            Assert.True(await ScalarBoolAsync(
                postgres,
                "SELECT has_schema_privilege('cvna_app', 'storage', 'USAGE')"));
            Assert.Equal(1, await ScalarLongAsync(
                postgres,
                "SELECT count(*) FROM pg_indexes WHERE schemaname = 'storage' AND tablename = 'storage_object' " +
                "AND indexname = 'ux_storage_object_tenant_bucket_key_version' AND indexdef LIKE 'CREATE UNIQUE INDEX%'"));
            Assert.Equal(1, await ScalarLongAsync(
                postgres,
                "SELECT count(*) FROM pg_indexes WHERE schemaname = 'storage' AND tablename = 'storage_object' " +
                "AND indexname = 'ix_storage_object_tenant_profile'"));
            Assert.Equal(1, await ScalarLongAsync(
                postgres,
                "SELECT count(*) FROM pg_constraint WHERE conname = 'fk_storage_object_tenant' AND contype = 'f'"));

            var profileFkDefinition = await ScalarStringAsync(
                postgres,
                "SELECT pg_get_constraintdef(oid) FROM pg_constraint " +
                "WHERE conname = 'fk_storage_object_profile' AND contype = 'f'");
            Assert.Contains("FOREIGN KEY (tenant_id, storage_profile_id)", profileFkDefinition, StringComparison.Ordinal);
            Assert.Contains("REFERENCES storage.storage_profile(tenant_id, id)", profileFkDefinition, StringComparison.Ordinal);

            var checkDefinitions = await ScalarStringAsync(
                postgres,
                "SELECT string_agg(c.conname || '=' || pg_get_constraintdef(c.oid), E'\\n' ORDER BY c.conname) " +
                "FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid " +
                "JOIN pg_namespace n ON n.oid = t.relnamespace " +
                "WHERE n.nspname = 'storage' AND t.relname = 'storage_object' AND c.contype = 'c'");
            Assert.Contains("AES-256-GCM:v1", checkDefinitions, StringComparison.Ordinal);
            Assert.Contains("COLLATE \"C\"", checkDefinitions, StringComparison.Ordinal);
            Assert.Contains("<= 217", checkDefinitions, StringComparison.Ordinal);

            await using var raw = await fixture.OpenAsync("cvna_app");
            Assert.Equal(0, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_object"));
            await SetTenantAsync(raw, TenantA);
            Assert.Equal(0, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_object"));
        });
    }

    [Fact]
    public async Task Persisted_hash_version_etag_fields_roundtrip_through_ef_and_remain_tenant_isolated()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var (membershipB, _) = await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var profileA = CreateProfile(TenantA, ProfileIdA, "primary", "hospital-a/prod/");
            var profileB = CreateProfile(TenantB, ProfileIdB, "primary", "hospital-b/prod/");
            var objectA = StorageObject.Create(
                profileA,
                ObjectIdA,
                VersionA,
                4096,
                Sha256Empty.ToUpperInvariant(),
                ETagA,
                StorageEncryptionMode.EnvelopeAesGcm,
                KmsKeyId,
                "AES-256-GCM:v1",
                ValidNonce,
                ValidTag,
                new DateTimeOffset(2027, 1, 1, 8, 30, 15, TimeSpan.FromHours(8)).AddTicks(17));
            var objectB = StorageObject.Create(
                profileB,
                ObjectIdB,
                VersionB,
                0,
                Sha256Abc,
                ETagB,
                StorageEncryptionMode.SseKms,
                KmsKeyId,
                "SSE-KMS:v1",
                null,
                null,
                CreatedAt);

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var contextA = new CloudVnaDbContext(CreateOptions(), accessor);
                contextA.StorageProfiles.Add(profileA);
                await contextA.SaveChangesAsync();
                contextA.StorageObjects.Add(objectA);
                await contextA.SaveChangesAsync();
            }
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["storage.admin"])))
            {
                await using var contextB = new CloudVnaDbContext(CreateOptions(), accessor);
                contextB.StorageProfiles.Add(profileB);
                await contextB.SaveChangesAsync();
                contextB.StorageObjects.Add(objectB);
                await contextB.SaveChangesAsync();
            }

            StorageObject loadedA;
            StorageObject loadedB;
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.read"])))
            {
                await using var contextA = new CloudVnaDbContext(CreateOptions(), accessor);
                await using var tx = await contextA.Database.BeginTransactionAsync();
                loadedA = await contextA.StorageObjects.AsNoTracking().SingleAsync(item => item.Id == ObjectIdA);
                Assert.Empty(await contextA.StorageObjects.AsNoTracking().Where(item => item.TenantId == TenantB).ToListAsync());
                await tx.CommitAsync();
            }
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["storage.read"])))
            {
                await using var contextB = new CloudVnaDbContext(CreateOptions(), accessor);
                await using var tx = await contextB.Database.BeginTransactionAsync();
                loadedB = await contextB.StorageObjects.AsNoTracking().SingleAsync(item => item.Id == ObjectIdB);
                Assert.Empty(await contextB.StorageObjects.AsNoTracking().Where(item => item.TenantId == TenantA).ToListAsync());
                await tx.CommitAsync();
            }

            Assert.Equal(TenantA, loadedA.TenantId);
            Assert.Equal(ProfileIdA, loadedA.StorageProfileId);
            Assert.Equal(objectA.ObjectKey, loadedA.ObjectKey);
            Assert.Equal(VersionA, loadedA.ObjectVersionId);
            Assert.Equal(4096, loadedA.ByteSize);
            Assert.Equal(Sha256Empty, loadedA.Sha256);
            Assert.Equal(ETagA, loadedA.ETag);
            Assert.NotEqual(loadedA.ETag, loadedA.Sha256);
            Assert.Equal(Sha256EmptyBase64, loadedA.ContentSha256Base64);
            Assert.Equal(StorageEncryptionMode.EnvelopeAesGcm, loadedA.EncryptionMode);
            Assert.Equal(KmsKeyId, loadedA.EncryptionKeyId);
            Assert.Equal("AES-256-GCM:v1", loadedA.EncryptionAlgVersion);
            Assert.Equal("AAECAwQFBgcICQoL", loadedA.Nonce);
            Assert.Equal(ValidTag, loadedA.Tag);
            Assert.Equal(CreatedAt.AddTicks(10), loadedA.CreatedAt);

            Assert.Equal(TenantB, loadedB.TenantId);
            Assert.Equal(ProfileIdB, loadedB.StorageProfileId);
            Assert.Equal(VersionB, loadedB.ObjectVersionId);
            Assert.Equal(0, loadedB.ByteSize);
            Assert.Equal(Sha256Abc, loadedB.Sha256);
            Assert.Equal(ETagB, loadedB.ETag);
            Assert.NotEqual(loadedB.ETag, loadedB.Sha256);
            Assert.Equal(Convert.ToBase64String(Convert.FromHexString(Sha256Abc)), loadedB.ContentSha256Base64);
            Assert.Equal(StorageEncryptionMode.SseKms, loadedB.EncryptionMode);
            Assert.Null(loadedB.Nonce);
            Assert.Null(loadedB.Tag);
            Assert.Equal(CreatedAt, loadedB.CreatedAt);

            await using var raw = await fixture.OpenAsync("cvna_app");
            Assert.Equal(0, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_object"));
            await SetTenantAsync(raw, TenantA);
            Assert.Equal(1, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_object"));
            Assert.Equal(
                $"{Sha256Empty}|{ETagA}|{VersionA}|EnvelopeAesGcm|{ValidNonce}|{ValidTag}",
                await ScalarStringAsync(
                    raw,
                    "SELECT sha256 || '|' || etag || '|' || object_version_id || '|' || encryption_mode || '|' || " +
                    "nonce || '|' || tag FROM storage.storage_object"));
            await SetTenantAsync(raw, TenantB);
            Assert.Equal(1, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_object"));
            Assert.Equal(
                $"{Sha256Abc}|{ETagB}|{VersionB}|SseKms|<null>|<null>",
                await ScalarStringAsync(
                    raw,
                    "SELECT sha256 || '|' || etag || '|' || object_version_id || '|' || encryption_mode || '|' || " +
                    "coalesce(nonce, '<null>') || '|' || coalesce(tag, '<null>') FROM storage.storage_object"));
        });
    }

    [Fact]
    public async Task Database_constraints_reject_invalid_metadata_duplicate_ids_cross_tenant_profile_and_rls_writes()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);

            await using var raw = await fixture.OpenAsync("cvna_app");
            await SetTenantAsync(raw, TenantA);
            await InsertProfileAsync(raw, TenantA, ProfileIdA, "primary", "hospital-a/prod/", true);
            await SetTenantAsync(raw, TenantB);
            await InsertProfileAsync(raw, TenantB, ProfileIdB, "primary", "hospital-b/prod/", true);
            await SetTenantAsync(raw, TenantA);

            await InsertObjectAsync(raw, TenantA, ObjectIdA, ProfileIdA, CanonicalKey(TenantA, ObjectIdA));

            await AssertPostgresErrorAsync(
                "23505",
                () => InsertObjectAsync(raw, TenantA, ObjectIdA, ProfileIdA, CanonicalKey(TenantA, ObjectIdA)));
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(raw, TenantA, Guid.NewGuid(), ProfileIdA, null, sha256: Sha256Empty.ToUpperInvariant()));
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(raw, TenantA, Guid.NewGuid(), ProfileIdA, null, etag: string.Empty));
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(raw, TenantA, Guid.NewGuid(), ProfileIdA, null, byteSize: -1));
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(
                    raw,
                    TenantA,
                    Guid.NewGuid(),
                    ProfileIdA,
                    null,
                    encryptionMode: "EnvelopeAesGcm",
                    nonce: null,
                    tag: null));

            // 信封模式 CHECK 还必须在数据库层拒绝空串、错误长度、非标准 Base64 与算法版本不匹配。
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(
                    raw,
                    TenantA,
                    Guid.NewGuid(),
                    ProfileIdA,
                    null,
                    encryptionMode: "EnvelopeAesGcm",
                    nonce: string.Empty,
                    tag: string.Empty,
                    algVersion: "AES-256-GCM:v1"));
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(
                    raw,
                    TenantA,
                    Guid.NewGuid(),
                    ProfileIdA,
                    null,
                    encryptionMode: "EnvelopeAesGcm",
                    nonce: "AAECAwQFBgcICQo=",
                    tag: ValidTag,
                    algVersion: "AES-256-GCM:v1"));
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(
                    raw,
                    TenantA,
                    Guid.NewGuid(),
                    ProfileIdA,
                    null,
                    encryptionMode: "EnvelopeAesGcm",
                    nonce: ValidNonce,
                    tag: "q83vEjRWeJq83vEjRWeJq84=",
                    algVersion: "AES-256-GCM:v1"));
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(
                    raw,
                    TenantA,
                    Guid.NewGuid(),
                    ProfileIdA,
                    null,
                    encryptionMode: "EnvelopeAesGcm",
                    nonce: ValidNonce,
                    tag: ValidTag,
                    algVersion: "AES-256-GCM:v2"));

            var mismatchedObjectId = Guid.NewGuid();
            var mismatchedKey = CanonicalKey(TenantA, Guid.NewGuid());
            await AssertPostgresErrorAsync(
                "23514",
                () => InsertObjectAsync(raw, TenantA, mismatchedObjectId, ProfileIdA, mismatchedKey));

            // object_key CHECK 与 profileKeyPrefix 规则同步：拒绝前导 _/- 与超过 128 字符的前缀。
            foreach (var invalidPrefix in new[] { "_bad/", "-bad/", new string('a', 129) + "/" })
            {
                var prefixedObjectId = Guid.NewGuid();
                var invalidKey = $"{invalidPrefix}tenants/{TenantA:D}/objects/{prefixedObjectId:D}";
                await AssertPostgresErrorAsync(
                    "23514",
                    () => InsertObjectAsync(raw, TenantA, prefixedObjectId, ProfileIdA, invalidKey));
            }

            // 版本标识与 ETag 必须为可见 ASCII（ETag 额外禁止双引号），拒绝尾部换行/空白/非 ASCII。
            foreach (var invalidVersion in new[] { VersionB + "\n", "v1\t", "v1 é" })
            {
                await AssertPostgresErrorAsync(
                    "23514",
                    () => InsertObjectAsync(
                        raw,
                        TenantA,
                        Guid.NewGuid(),
                        ProfileIdA,
                        null,
                        objectVersionId: invalidVersion));
            }

            foreach (var invalidEtag in new[] { "\"quoted\"", "etag with space", "etag\n", "etag é" })
            {
                await AssertPostgresErrorAsync(
                    "23514",
                    () => InsertObjectAsync(
                        raw,
                        TenantA,
                        Guid.NewGuid(),
                        ProfileIdA,
                        null,
                        etag: invalidEtag));
            }

            var rlsRejectedId = Guid.NewGuid();
            await AssertPostgresErrorAsync(
                "42501",
                () => InsertObjectAsync(
                    raw,
                    TenantB,
                    rlsRejectedId,
                    ProfileIdB,
                    CanonicalKey(TenantB, rlsRejectedId)));

            var crossProfileObjectId = Guid.NewGuid();
            await AssertPostgresErrorAsync(
                "23503",
                () => InsertObjectAsync(
                    raw,
                    TenantA,
                    crossProfileObjectId,
                    ProfileIdB,
                    CanonicalKey(TenantA, crossProfileObjectId)));

            Assert.Equal(1, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_object"));
            await SetTenantAsync(raw, TenantB);
            Assert.Equal(0, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_object"));
        });
    }

    private static StorageProfile CreateProfile(Guid tenantId, Guid profileId, string name, string keyPrefix) =>
        StorageProfile.Create(
            tenantId,
            profileId,
            name,
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            "cvna-e1-primary",
            keyPrefix,
            "vault://kv/cvna/s3",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);

    private static string CanonicalKey(Guid tenantId, Guid objectId) =>
        $"hospital-a/prod/tenants/{tenantId:D}/objects/{objectId:D}";

    private static async Task InsertProfileAsync(
        NpgsqlConnection connection,
        Guid tenantId,
        Guid profileId,
        string name,
        string keyPrefix,
        bool defaultForNewObjects)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO storage.storage_profile(
                tenant_id, id, name, provider_type, endpoint, region, bucket_name, key_prefix,
                credential_secret_ref, encryption_mode, encryption_key_ref,
                default_for_new_objects, read_enabled, write_enabled, lifecycle_class, status)
            VALUES (@tenant_id, @id, @name, 'S3', 'https://s3.ap-southeast-1.amazonaws.com', 'ap-southeast-1',
                'cvna-e1-primary', @key_prefix, 'vault://kv/cvna/s3', 'SseKms', @encryption_key_ref,
                @default_for_new_objects, true, true, 'Standard', 'Active')
            """;
        command.Parameters.AddWithValue("tenant_id", tenantId);
        command.Parameters.AddWithValue("id", profileId);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("key_prefix", keyPrefix);
        command.Parameters.AddWithValue("encryption_key_ref", KmsKeyId);
        command.Parameters.AddWithValue("default_for_new_objects", defaultForNewObjects);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task InsertObjectAsync(
        NpgsqlConnection connection,
        Guid tenantId,
        Guid objectId,
        Guid profileId,
        string? objectKey = null,
        Guid? keyObjectId = null,
        long byteSize = 4096,
        string? sha256 = null,
        string? etag = null,
        string encryptionMode = "SseKms",
        string? nonce = null,
        string? tag = null,
        string algVersion = "SSE-KMS:v1",
        string? objectVersionId = null)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO storage.storage_object(
                tenant_id, id, storage_profile_id, bucket, object_key, object_version_id, byte_size, sha256, etag,
                encryption_mode, key_id, alg_version, nonce, tag, created_at)
            VALUES (@tenant_id, @id, @storage_profile_id, 'cvna-e1-primary', @object_key, @object_version_id,
                @byte_size, @sha256, @etag, @encryption_mode, @key_id, @alg_version, @nonce, @tag, @created_at)
            """;
        command.Parameters.AddWithValue("tenant_id", tenantId);
        command.Parameters.AddWithValue("id", objectId);
        command.Parameters.AddWithValue("storage_profile_id", profileId);
        command.Parameters.AddWithValue(
            "object_key",
            objectKey ?? CanonicalKey(tenantId, keyObjectId ?? objectId));
        command.Parameters.AddWithValue("object_version_id", objectVersionId ?? VersionB);
        command.Parameters.AddWithValue("byte_size", byteSize);
        command.Parameters.AddWithValue("sha256", sha256 ?? Sha256Empty);
        command.Parameters.AddWithValue("etag", etag ?? "etag-" + objectId.ToString("N"));
        command.Parameters.AddWithValue("encryption_mode", encryptionMode);
        command.Parameters.AddWithValue("key_id", KmsKeyId);
        command.Parameters.AddWithValue("alg_version", algVersion);
        command.Parameters.AddWithValue("nonce", (object?)nonce ?? DBNull.Value);
        command.Parameters.AddWithValue("tag", (object?)tag ?? DBNull.Value);
        command.Parameters.AddWithValue("created_at", CreatedAt);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task AssertPostgresErrorAsync(string expectedSqlState, Func<Task> action)
    {
        var exception = await Assert.ThrowsAsync<PostgresException>(action);
        Assert.Equal(expectedSqlState, exception.SqlState);
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task<bool> ScalarBoolAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToBoolean(await command.ExecuteScalarAsync());
    }

    private static async Task<string> ScalarStringAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? string.Empty;
    }
}
