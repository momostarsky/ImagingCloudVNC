using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M1-T03-S03：StorageProfile 与 ObjectKey 跨租户隔离端到端联动（TC-MT-020）。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T03-S03")]
public sealed class StorageProfileObjectKeyIsolationTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ObjectIdA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ObjectIdB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private DbContextOptions<CloudVnaDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(fixture.BuildConnectionString("cvna_app"), npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    [Fact]
    public async Task Profiles_loaded_from_db_and_their_object_keys_remain_tenant_and_profile_scoped()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var (membershipB, _) = await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var profileA1 = CreateProfile(TenantA, "shared", "shared/prod/", true);
            var profileA2 = CreateProfile(TenantA, "secondary", "hospital-a/prod/", false);
            var profileB = CreateProfile(TenantB, "shared", "shared/prod/", true);

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var contextA = new CloudVnaDbContext(CreateOptions(), accessor);
                contextA.StorageProfiles.Add(profileA1);
                contextA.StorageProfiles.Add(profileA2);
                await contextA.SaveChangesAsync();
            }
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["storage.admin"])))
            {
                await using var contextB = new CloudVnaDbContext(CreateOptions(), accessor);
                contextB.StorageProfiles.Add(profileB);
                await contextB.SaveChangesAsync();
            }

            List<StorageProfile> loadedA;
            List<StorageProfile> loadedB;
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.read"])))
            {
                await using var contextA = new CloudVnaDbContext(CreateOptions(), accessor);
                await using var tx = await contextA.Database.BeginTransactionAsync();
                loadedA = await contextA.StorageProfiles.OrderBy(p => p.Name).ToListAsync();
                await tx.CommitAsync();
            }
            using (accessor.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["storage.read"])))
            {
                await using var contextB = new CloudVnaDbContext(CreateOptions(), accessor);
                await using var tx = await contextB.Database.BeginTransactionAsync();
                loadedB = await contextB.StorageProfiles.OrderBy(p => p.Name).ToListAsync();
                await tx.CommitAsync();
            }

            Assert.Equal(2, loadedA.Count);
            Assert.Single(loadedB);
            var loadedA1 = loadedA.Single(p => p.Id == profileA1.Id);
            var loadedA2 = loadedA.Single(p => p.Id == profileA2.Id);
            var loadedB1 = loadedB.Single(p => p.Id == profileB.Id);

            var builderA1 = new ObjectKeyBuilder(loadedA1.TenantId, loadedA1.KeyPrefix);
            var builderA2 = new ObjectKeyBuilder(loadedA2.TenantId, loadedA2.KeyPrefix);
            var builderB = new ObjectKeyBuilder(loadedB1.TenantId, loadedB1.KeyPrefix);
            var keyA1 = builderA1.Build(ObjectIdA);
            var keyA2 = builderA2.Build(ObjectIdA);
            var keyB = builderB.Build(ObjectIdB);

            Assert.Equal(keyA1, builderA1.EnsureWithinProfile(keyA1));
            Assert.Equal(keyA2, builderA2.EnsureWithinProfile(keyA2));
            Assert.Equal(keyB, builderB.EnsureWithinProfile(keyB));

            AssertRejected(builderA1, keyB, ObjectKeyErrorCodes.TenantMismatch);
            AssertRejected(builderA2, keyB, ObjectKeyErrorCodes.OutOfProfile);
            AssertRejected(builderB, keyA1, ObjectKeyErrorCodes.TenantMismatch);
            AssertRejected(builderB, keyA2, ObjectKeyErrorCodes.OutOfProfile);
            AssertRejected(builderA1, keyA2, ObjectKeyErrorCodes.OutOfProfile);
            AssertRejected(builderA2, keyA1, ObjectKeyErrorCodes.OutOfProfile);

            await using (var raw = await fixture.OpenAsync("cvna_app"))
            {
                Assert.Equal(0, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_profile"));
                await SetTenantAsync(raw, TenantA);
                Assert.Equal(2, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_profile"));
                await SetTenantAsync(raw, TenantB);
                Assert.Equal(1, await ScalarLongAsync(raw, "SELECT count(*) FROM storage.storage_profile"));
            }

            output.WriteLine(
                "S03 profile-key isolation metrics: tenantAProfiles=2 tenantBProfiles=1 rawNoContext=0 rawA=2 rawB=1 " +
                "acceptedOwn=3 acceptedUnauthorized=0 crossTenantRejected=2 crossProfileRejected=4");
        });
    }

    private static StorageProfile CreateProfile(Guid tenantId, string name, string keyPrefix, bool defaultForNewObjects) =>
        StorageProfile.Create(
            tenantId,
            Guid.NewGuid(),
            name,
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            "cvna-e1-primary",
            keyPrefix,
            "vault://kv/cvna/s3",
            StorageEncryptionMode.SseKms,
            "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
            defaultForNewObjects,
            true,
            true,
            StorageLifecycleClass.Standard);

    private static void AssertRejected(ObjectKeyBuilder builder, string objectKey, string expectedErrorCode)
    {
        var exception = Assert.Throws<ObjectKeyGuardException>(() => builder.EnsureWithinProfile(objectKey));
        Assert.Equal(expectedErrorCode, exception.ErrorCode);
    }

    private static async Task SetTenantAsync(Npgsql.NpgsqlConnection connection, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.tenant_id', @tenant, false)";
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(Npgsql.NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
