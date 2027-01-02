using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Audit;
using CloudVNA.Infrastructure.Storage;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Application.Orphans;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Application.Security;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M1-T08：Orphan GC 真实 PostgreSQL/RLS、凭据解析、删除守卫与批次审计验证。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class StorageOrphanGcRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProfileA = Guid.Parse("a8a8a8a8-1111-4111-8111-111111111111");
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Kek = Enumerable.Range(21, 32).Select(i => (byte)i).ToArray();
    private const string Bucket = "cvna-gc-bucket";
    private const string Prefix = "hosp/";
    private const string KeyId = "local-kek://t08-gc";

    [Fact]
    [Trait("Requirement", "CVNA-M1-T08-S03")]
    public async Task Orphan_gc_dry_run_and_execute_only_delete_candidates_and_write_audit_batch()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var clock = new FixedTimeProvider(Now);
            var referenced = Key(Guid.Parse("00000000-0000-0000-0000-000000000046"));
            var orphan = Key(Guid.Parse("00000000-0000-0000-0000-000000000042"));
            var inGrace = Key(Guid.Parse("00000000-0000-0000-0000-000000000043"));
            var protectedKey = Key(Guid.Parse("00000000-0000-0000-0000-000000000044"));
            var protectedPrefixKey = Prefix + "exports/batch-1/tmp";
            const string outside = "other/tenants/00000000-0000-0000-0000-000000000045/objects/x";
            var state = new FakeObjectStoreState();
            state.Objects[orphan] = new OrphanBucketObject(orphan, 11, Now.AddHours(-48));
            state.Objects[inGrace] = new OrphanBucketObject(inGrace, 12, Now.AddHours(-1));
            state.Objects[protectedKey] = new OrphanBucketObject(protectedKey, 13, Now.AddHours(-48));
            state.Objects[protectedPrefixKey] = new OrphanBucketObject(protectedPrefixKey, 14, Now.AddHours(-48));
            state.Objects[outside] = new OrphanBucketObject(outside, 15, Now.AddHours(-48));

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(accessor);
                var profile = CreateProfile();
                context.StorageProfiles.Add(profile);
                context.StorageObjects.Add(StorageObject.Create(
                    profile, Guid.Parse("00000000-0000-0000-0000-000000000046"), "v1", 10,
                    new string('a', 64), "etag-ref-1", StorageEncryptionMode.SseKms, "alias/cvna-gc", "v1",
                    null, null, Now));
                await context.SaveChangesAsync();
                var credentialService = CreateCredentialService(context, clock);
                await credentialService.StoreCredentialAsync(
                    ProfileA, new CredentialWriteRequest("AKIA-GC-ACCESS", "GC-SECRET-VALUE"), Guid.NewGuid(), Guid.NewGuid());
                state.Objects[referenced] = new OrphanBucketObject(referenced, 10, Now.AddHours(-48));

                var service = new StorageOrphanGcService(
                    context, new FakeProviderFactory(state), credentialService, clock);
                var request = new OrphanGcRequest(
                    ProfileA, TimeSpan.FromHours(24), dryRun: true,
                    protectedKeys: [protectedKey], protectedPrefixes: [Prefix + "exports/"]);

                var dryRun = await service.RunAsync(request);
                Assert.True(dryRun.DryRun);
                Assert.Empty(dryRun.DeletedKeys);
                Assert.Null(dryRun.AuditId);
                Assert.Equal(new[] { orphan }, dryRun.DryRunReport.WouldDelete.Select(entry => entry.Key).ToArray());
                Assert.Empty(state.DeletedRelativeKeys);
                Assert.All(state.ListPrefixes, prefix => Assert.Equal(Prefix, prefix));

                var executeRequest = new OrphanGcRequest(
                    ProfileA, TimeSpan.FromHours(24), dryRun: false,
                    protectedKeys: [protectedKey], protectedPrefixes: [Prefix + "exports/"]);
                var executed = await service.RunAsync(executeRequest);
                Assert.False(executed.DryRun);
                Assert.Equal(new[] { orphan }, executed.DeletedKeys.ToArray());
                Assert.Empty(executed.Failures);
                Assert.Equal(new[] { orphan[Prefix.Length..] }, state.DeletedRelativeKeys.ToArray());
                Assert.Equal(dryRun.DryRunReport.ToCanonicalJson(), executed.DryRunReport.ToCanonicalJson());
                Assert.NotNull(executed.AuditId);

                Assert.DoesNotContain(orphan, state.Objects.Keys);
                Assert.Contains(referenced, state.Objects.Keys);
                Assert.Contains(inGrace, state.Objects.Keys);
                Assert.Contains(protectedKey, state.Objects.Keys);
                Assert.Contains(protectedPrefixKey, state.Objects.Keys);
                Assert.Contains(outside, state.Objects.Keys);

                await using var auditTx = await context.Database.BeginTransactionAsync();
                var auditRows = await context.AuditLogs.AsNoTracking()
                    .Where(row => row.Action == StorageOrphanGcService.ActionOrphanGcBatch)
                    .ToListAsync();
                await auditTx.CommitAsync();
                var audit = Assert.Single(auditRows);
                Assert.Equal(StorageOrphanGcService.ActionOrphanGcBatch, audit.Action);
                Assert.Equal(AuditOutcome.Success, audit.Outcome);
                Assert.Equal(ProfileA.ToString("D"), audit.TargetId);
                Assert.Contains("\"deletedCount\":1", audit.MetadataJson, StringComparison.Ordinal);
                Assert.Contains("\"candidateCount\":1", audit.MetadataJson, StringComparison.Ordinal);
                Assert.Contains(orphan, audit.MetadataJson, StringComparison.Ordinal);
                Assert.DoesNotContain(referenced, audit.MetadataJson, StringComparison.Ordinal);
                output.WriteLine(
                    "T08_S03_WORKER_AUDIT=PASS dryrun_equal=true deleted=1 protected_deleted=0 referenced_deleted=0 " +
                    "in_grace_deleted=0 outside_deleted=0 audit_rows=1 tenant_isolated=true");
            }

            var accessorB = new TenantContextAccessor();
            using (accessorB.Push(new SystemJobTenantContext(TenantB, jobId: Guid.NewGuid())))
            {
                await using var contextB = CreateContext(accessorB);
                var serviceB = new StorageOrphanGcService(
                    contextB, new FakeProviderFactory(state), CreateCredentialService(contextB, clock), clock);
                var denied = await Assert.ThrowsAsync<InvalidOperationException>(() => serviceB.RunAsync(
                    new OrphanGcRequest(ProfileA, TimeSpan.FromHours(24), dryRun: true)));
                Assert.Contains("StorageProfile", denied.Message, StringComparison.Ordinal);
            }
        });
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T08-S04")]
    public async Task Interrupted_gc_batch_recovers_on_retry_with_zero_misdelete_and_consistent_dry_run()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var clock = new FixedTimeProvider(Now);
            var orphanA = Key(Guid.Parse("00000000-0000-0000-0000-000000000051"));
            var orphanB = Key(Guid.Parse("00000000-0000-0000-0000-000000000052"));
            var referenced = Key(Guid.Parse("00000000-0000-0000-0000-000000000055"));
            var protectedKey = Key(Guid.Parse("00000000-0000-0000-0000-000000000054"));
            var state = new FakeObjectStoreState();
            state.Objects[orphanA] = new OrphanBucketObject(orphanA, 21, Now.AddHours(-48));
            state.Objects[orphanB] = new OrphanBucketObject(orphanB, 22, Now.AddHours(-48));
            state.Objects[protectedKey] = new OrphanBucketObject(protectedKey, 24, Now.AddHours(-48));

            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(accessor);
                var profile = CreateProfile();
                context.StorageProfiles.Add(profile);
                context.StorageObjects.Add(StorageObject.Create(
                    profile, Guid.Parse("00000000-0000-0000-0000-000000000055"), "v1", 10,
                    new string('b', 64), "etag-ref-2", StorageEncryptionMode.SseKms, "alias/cvna-gc", "v1",
                    null, null, Now));
                await context.SaveChangesAsync();
                var credentialService = CreateCredentialService(context, clock);
                await credentialService.StoreCredentialAsync(
                    ProfileA, new CredentialWriteRequest("AKIA-GC-ACCESS", "GC-SECRET-VALUE"), Guid.NewGuid(), Guid.NewGuid());
                state.Objects[referenced] = new OrphanBucketObject(referenced, 23, Now.AddHours(-48));

                var service = new StorageOrphanGcService(
                    context, new FakeProviderFactory(state), credentialService, clock);
                OrphanGcRequest Request(bool dryRun) => new(
                    ProfileA, TimeSpan.FromHours(24), dryRun, protectedKeys: [protectedKey]);
                var dryRun = await service.RunAsync(Request(true));
                var expected = new[] { orphanA, orphanB }.OrderBy(key => key, StringComparer.Ordinal).ToArray();
                Assert.Equal(expected, dryRun.DryRunReport.WouldDelete.Select(entry => entry.Key).ToArray());

                state.FailRelativeKeys.Add(orphanB[Prefix.Length..]);
                var first = await service.RunAsync(Request(false));
                Assert.Equal(new[] { orphanA }, first.DeletedKeys.ToArray());
                var failure = Assert.Single(first.Failures);
                Assert.Equal(orphanB, failure.Key);
                Assert.Equal(nameof(S3ErrorCategory.Timeout), failure.ErrorCode);
                Assert.Contains(orphanB, state.Objects.Keys);
                Assert.Contains(referenced, state.Objects.Keys);
                Assert.Contains(protectedKey, state.Objects.Keys);

                state.FailRelativeKeys.Clear();
                var retry = await service.RunAsync(Request(false));
                Assert.Equal(new[] { orphanB }, retry.DeletedKeys.ToArray());
                Assert.Empty(retry.Failures);
                var totalDeleted = first.DeletedKeys.Concat(retry.DeletedKeys)
                    .OrderBy(key => key, StringComparer.Ordinal).ToArray();
                Assert.Equal(expected, totalDeleted);
                Assert.Equal(0, totalDeleted.Count(key => key == referenced || key == protectedKey));
                Assert.Equal(
                    new[] { referenced, protectedKey }.OrderBy(key => key, StringComparer.Ordinal).ToArray(),
                    state.Objects.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());

                await using var auditTx = await context.Database.BeginTransactionAsync();
                var auditRows = await context.AuditLogs.AsNoTracking()
                    .Where(row => row.Action == StorageOrphanGcService.ActionOrphanGcBatch)
                    .OrderBy(row => row.SequenceNo).ToListAsync();
                await auditTx.CommitAsync();
                Assert.Equal(2, auditRows.Count);
                Assert.Equal(AuditOutcome.Failure, auditRows[0].Outcome);
                Assert.Contains("\"failedCount\":1", auditRows[0].MetadataJson, StringComparison.Ordinal);
                Assert.Equal(AuditOutcome.Success, auditRows[1].Outcome);
                Assert.Contains("\"deletedCount\":1", auditRows[1].MetadataJson, StringComparison.Ordinal);
                output.WriteLine(
                    "T08_S04_CHAOS_RECON=PASS first_deleted=1 failed=1 retry_deleted=1 dryrun_equal=true " +
                    "misdeleted=0 audit_rows=2");
            }
        });
    }

    private CloudVnaDbContext CreateContext(TenantContextAccessor accessor) =>
        new(
            new DbContextOptionsBuilder<CloudVnaDbContext>()
                .UseNpgsql(
                    fixture.BuildConnectionString("cvna_app"),
                    npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
                .AddTenantContextEnforcement()
                .Options,
            accessor);

    private static StorageCredentialService CreateCredentialService(CloudVnaDbContext context, TimeProvider clock) =>
        new(
            context,
            new StorageCredentialProtector(new FixedKeyProvider(Kek)),
            KeyId,
            clock);

    private static StorageProfile CreateProfile() =>
        StorageProfile.Create(
            TenantA, ProfileA, "t08-orphan-gc", StorageProviderType.S3,
            "http://127.0.0.1:9000", "us-east-1", Bucket, Prefix,
            "vault://kv/cvna/gc", StorageEncryptionMode.SseKms, "alias/cvna-gc",
            false, true, true, StorageLifecycleClass.Standard);

    private static string Key(Guid objectId) => ObjectKeyRules.Build(TenantA, objectId, Prefix);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedKeyProvider(byte[] key) : ICredentialKeyProvider
    {
        public ValueTask<byte[]> GetKeyAsync(string keyId, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(key.ToArray());
    }

    private sealed class FakeObjectStoreState
    {
        public Dictionary<string, OrphanBucketObject> Objects { get; } = new(StringComparer.Ordinal);
        public List<string> DeletedRelativeKeys { get; } = [];
        public List<string> ListPrefixes { get; } = [];
        public HashSet<string> FailRelativeKeys { get; } = new(StringComparer.Ordinal);
    }

    private sealed class FakeProviderFactory(FakeObjectStoreState state) : IS3ProviderFactory
    {
        public IS3Provider Create(StorageProfile profile, S3ProviderCredentials credentials, S3ProviderOptions? options = null) =>
            new FakeProvider(state);
    }

    private sealed class FakeProvider(FakeObjectStoreState state) : IS3Provider, IS3OrphanObjectStore
    {
        public string BucketName => Bucket;

        public Task<OrphanObjectPage> ListObjectsAsync(
            string prefix, string? continuationToken = null, CancellationToken cancellationToken = default)
        {
            state.ListPrefixes.Add(prefix);
            return Task.FromResult(new OrphanObjectPage(state.Objects.Values.ToArray(), null));
        }

        public Task DeleteObjectAsync(string objectKey, string? versionId = null, CancellationToken cancellationToken = default)
        {
            if (state.FailRelativeKeys.Contains(objectKey))
            {
                throw new S3ProviderException(
                    "DeleteObject", S3ErrorCategory.Timeout, isRetryable: true, attempts: 3);
            }

            var fullKey = Prefix + objectKey;
            state.Objects.Remove(fullKey);
            state.DeletedRelativeKeys.Add(objectKey);
            return Task.CompletedTask;
        }

        public Task<S3PutResult> PutAsync(S3PutRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3ObjectContent?> GetAsync(string objectKey, string? versionId = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3ObjectInfo?> HeadAsync(string objectKey, string? versionId = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3MultipartUpload> InitiateMultipartUploadAsync(S3MultipartInitiateRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3UploadedPart> UploadPartAsync(S3UploadPartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3PutResult> CompleteMultipartUploadAsync(S3CompleteMultipartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task AbortMultipartUploadAsync(string objectKey, string uploadId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3PutResult> PutMultipartAsync(S3MultipartPutRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
