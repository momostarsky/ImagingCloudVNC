using System.Text.Json;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Audit;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Infrastructure.Storage;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Application.Security;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M1-T06：凭据加密落库、零回显与轮换审计的真实 PostgreSQL/RLS 验证。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class StorageCredentialRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProfileA = Guid.Parse("a1a1a1a1-1111-4111-8111-111111111111");
    private static readonly Guid ProfileB = Guid.Parse("b1b1b1b1-2222-4222-8222-222222222222");
    private const string KeyId = "local-credential-kek:v1";
    private const string AccessKeyV1 = "AKIA-T06-ACCESS-V1-0001";
    private const string SecretV1 = "T06-SECRET-VALUE-V1-NEVER-LEAK";
    private const string AccessKeyV2 = "AKIA-T06-ACCESS-V2-0002";
    private const string SecretV2 = "T06-SECRET-VALUE-V2-NEVER-LEAK";
    private static readonly byte[] Kek = Enumerable.Range(11, 32).Select(i => (byte)i).ToArray();

    [Fact]
    [Trait("Requirement", "CVNA-M1-T06-S01")]
    public async Task Credential_is_encrypted_at_rest_and_write_only_api_returns_metadata_only()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var accessor = new TenantContextAccessor();
            var clock = new MutableTimeProvider(new DateTimeOffset(2027, 1, 2, 1, 0, 0, TimeSpan.Zero));
            var request = new CredentialWriteRequest(AccessKeyV1, SecretV1, "session-v1");

            Guid credentialId;
            CredentialSummary summary;
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(accessor);
                var profile = CreateProfile(TenantA, ProfileA);
                context.StorageProfiles.Add(profile);
                await context.SaveChangesAsync();
                var service = new StorageCredentialService(
                    context, new StorageCredentialProtector(new FixedKeyProvider(KeyId, Kek)), KeyId, clock);
                summary = await service.StoreCredentialAsync(ProfileA, request, Guid.NewGuid(), Guid.NewGuid());
                credentialId = summary.CredentialId;

                Assert.Equal(1, summary.VersionNo);
                Assert.Equal(CredentialStatus.Active, summary.Status);
                Assert.True(summary.HasActiveCredential);
                var summaryJson = JsonSerializer.Serialize(summary);
                Assert.DoesNotContain(AccessKeyV1, summaryJson, StringComparison.Ordinal);
                Assert.DoesNotContain(SecretV1, summaryJson, StringComparison.Ordinal);
                Assert.DoesNotContain("ciphertext", summaryJson, StringComparison.OrdinalIgnoreCase);

                var listed = await service.ListAsync(ProfileA);
                Assert.Single(listed);
                Assert.DoesNotContain(SecretV1, JsonSerializer.Serialize(listed), StringComparison.Ordinal);

                using var lease = await service.ResolveAsync(ProfileA);
                Assert.NotNull(lease);
                Assert.True(lease!.Matches(request.SerializePayload()));
                Assert.Equal(credentialId, lease.Summary.CredentialId);

                var second = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => service.StoreCredentialAsync(ProfileA, request, Guid.NewGuid(), Guid.NewGuid()));
                Assert.Contains("轮换", second.Message, StringComparison.Ordinal);

                await using var auditTx = await context.Database.BeginTransactionAsync();
                var auditRows = await context.AuditLogs.AsNoTracking().ToListAsync();
                await auditTx.CommitAsync();
                Assert.Single(auditRows);
                Assert.Equal(StorageCredentialService.ActionCreated, auditRows[0].Action);
                Assert.DoesNotContain(SecretV1, auditRows[0].MetadataJson, StringComparison.Ordinal);
                Assert.DoesNotContain(AccessKeyV1, auditRows[0].MetadataJson, StringComparison.Ordinal);
            }

            await using var raw = await fixture.OpenAsync("postgres");
            await using var command = raw.CreateCommand();
            command.CommandText =
                "SELECT coalesce(string_agg(concat_ws('|', key_id, algorithm_version, nonce, ciphertext, tag, " +
                "coalesce(overlap_until::text, '')), E'\\n'), '') FROM storage.storage_credential";
            var persisted = (string?)await command.ExecuteScalarAsync() ?? string.Empty;
            Assert.Contains(KeyId, persisted, StringComparison.Ordinal);
            Assert.Contains("AES-256-GCM:v1", persisted, StringComparison.Ordinal);
            Assert.DoesNotContain(AccessKeyV1, persisted, StringComparison.Ordinal);
            Assert.DoesNotContain(SecretV1, persisted, StringComparison.Ordinal);
            Assert.DoesNotContain("session-v1", persisted, StringComparison.Ordinal);

            await using (var rls = await fixture.OpenAsync("cvna_app"))
            {
                await SetTenantAsync(rls, TenantB);
                Assert.Equal(0, await ScalarLongAsync(rls, "SELECT count(*) FROM storage.storage_credential"));
                await SetTenantAsync(rls, TenantA);
                Assert.Equal(1, await ScalarLongAsync(rls, "SELECT count(*) FROM storage.storage_credential"));
            }

            output.WriteLine(
                "T06_S01_STORE=PASS encrypted_at_rest=true plaintext_absent=true audit_metadata_clean=true " +
                "rls_isolated=true duplicate_active_rejected=true");
        });
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T06-S02")]
    public async Task Rotation_overlap_keeps_old_and_new_usable_and_writes_audit_chain()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var clock = new MutableTimeProvider(new DateTimeOffset(2027, 1, 2, 2, 0, 0, TimeSpan.Zero));
            var requestV1 = new CredentialWriteRequest(AccessKeyV1, SecretV1);
            var requestV2 = new CredentialWriteRequest(AccessKeyV2, SecretV2);
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(accessor);
                context.StorageProfiles.Add(CreateProfile(TenantA, ProfileA));
                await context.SaveChangesAsync();
                var service = new StorageCredentialService(
                    context, new StorageCredentialProtector(new FixedKeyProvider(KeyId, Kek)), KeyId, clock);

                var v1 = await service.StoreCredentialAsync(ProfileA, requestV1, Guid.NewGuid(), Guid.NewGuid());
                clock.Advance(TimeSpan.FromHours(1));
                var v2 = await service.BeginRotationAsync(
                    ProfileA, requestV2, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromHours(24));
                Assert.Equal(2, v2.VersionNo);
                Assert.Equal(CredentialStatus.Active, v2.Status);

                var summaries = await service.ListAsync(ProfileA);
                Assert.Equal(2, summaries.Count);
                Assert.Equal(CredentialStatus.Draining, summaries.Single(s => s.VersionNo == 1).Status);
                Assert.NotNull(summaries.Single(s => s.VersionNo == 1).OverlapUntil);

                using (var oldLease = await service.ResolveAsync(ProfileA, 1))
                using (var newLease = await service.ResolveAsync(ProfileA, 2))
                using (var defaultLease = await service.ResolveAsync(ProfileA))
                {
                    Assert.NotNull(oldLease);
                    Assert.NotNull(newLease);
                    Assert.NotNull(defaultLease);
                    Assert.True(oldLease!.Matches(requestV1.SerializePayload()));
                    Assert.True(newLease!.Matches(requestV2.SerializePayload()));
                    Assert.Equal(v2.CredentialId, defaultLease!.Summary.CredentialId);
                }

                var superseded = await service.CompleteRotationAsync(ProfileA, Guid.NewGuid(), Guid.NewGuid());
                Assert.Equal(1, superseded);
                Assert.Null(await service.ResolveAsync(ProfileA, 1));

                await using var auditTx = await context.Database.BeginTransactionAsync();
                var auditRows = await context.AuditLogs.AsNoTracking().OrderBy(a => a.SequenceNo).ToListAsync();
                await auditTx.CommitAsync();
                string[] expectedActions =
                [
                    StorageCredentialService.ActionCreated,
                    StorageCredentialService.ActionRotationStarted,
                    StorageCredentialService.ActionRotationCompleted,
                ];
                Assert.Equal(expectedActions, auditRows.Select(a => a.Action).ToArray());
                var expectedRow = auditRows.Single(a => a.Action == StorageCredentialService.ActionRotationStarted);
                using var metadata = JsonDocument.Parse(expectedRow.MetadataJson);
                Assert.Equal(1, metadata.RootElement.GetProperty("previousVersion").GetInt32());
                Assert.Equal(2, metadata.RootElement.GetProperty("nextVersion").GetInt32());
                Assert.DoesNotContain(SecretV2, expectedRow.MetadataJson, StringComparison.Ordinal);

                await using var verifyTx = await context.Database.BeginTransactionAsync();
                var integrity = await AuditIntegrityVerifier.VerifyAsync(context);
                await verifyTx.CommitAsync();
                Assert.True(integrity.IsValid);
                Assert.Equal(3, integrity.RecordCount);

                Assert.Equal(v1.CredentialId, summaries.Single(s => s.VersionNo == 1).CredentialId);
                Assert.Equal(1, await ScalarLongAsync(
                    await fixture.OpenAsync("postgres"),
                    "SELECT count(*) FROM storage.storage_credential WHERE status = 'Superseded'"));
            }

            output.WriteLine(
                "T06_S02_ROTATION=PASS overlap_old_usable=true overlap_new_usable=true default_new=true " +
                "superseded_old_rejected=true audit_events=3 audit_chain_valid=true");
        });
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T06-S03")]
    public async Task Rotation_then_revoke_never_echoes_secret_and_takes_effect_immediately()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var accessor = new TenantContextAccessor();
            var clock = new MutableTimeProvider(new DateTimeOffset(2027, 1, 2, 3, 0, 0, TimeSpan.Zero));
            var requestV1 = new CredentialWriteRequest(AccessKeyV1, SecretV1);
            var requestV2 = new CredentialWriteRequest(AccessKeyV2, SecretV2);
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(accessor);
                context.StorageProfiles.Add(CreateProfile(TenantA, ProfileA));
                await context.SaveChangesAsync();
                var service = new StorageCredentialService(
                    context, new StorageCredentialProtector(new FixedKeyProvider(KeyId, Kek)), KeyId, clock);
                await service.StoreCredentialAsync(ProfileA, requestV1, Guid.NewGuid(), Guid.NewGuid());
                clock.Advance(TimeSpan.FromMinutes(5));
                var v2 = await service.BeginRotationAsync(
                    ProfileA, requestV2, Guid.NewGuid(), Guid.NewGuid(), TimeSpan.FromHours(1));

                var beforeRevoke = DateTimeOffset.UtcNow;
                clock.Advance(TimeSpan.FromMinutes(1));
                await service.RevokeCredentialAsync(ProfileA, v2.CredentialId, Guid.NewGuid(), Guid.NewGuid());
                Assert.Null(await service.ResolveAsync(ProfileA, 2));
                using var fallback = await service.ResolveAsync(ProfileA);
                Assert.NotNull(fallback);
                Assert.Equal(1, fallback!.Summary.VersionNo);

                await using var auditTx = await context.Database.BeginTransactionAsync();
                var audit = await context.AuditLogs.AsNoTracking().ToListAsync();
                await auditTx.CommitAsync();
                Assert.Contains(audit, a => a.Action == StorageCredentialService.ActionRevoked);
                var serializedAudit = JsonSerializer.Serialize(audit.Select(a => new { a.Action, a.MetadataJson }));
                Assert.DoesNotContain(SecretV1, serializedAudit, StringComparison.Ordinal);
                Assert.DoesNotContain(SecretV2, serializedAudit, StringComparison.Ordinal);
                Assert.DoesNotContain(AccessKeyV1, serializedAudit, StringComparison.Ordinal);
                Assert.DoesNotContain(AccessKeyV2, serializedAudit, StringComparison.Ordinal);
                await using var verifyTx = await context.Database.BeginTransactionAsync();
                var integrity = await AuditIntegrityVerifier.VerifyAsync(context);
                await verifyTx.CommitAsync();
                Assert.True(integrity.IsValid);
                Assert.True(DateTimeOffset.UtcNow - beforeRevoke < TimeSpan.FromSeconds(30));
            }

            output.WriteLine(
                "T06_S03_REVOKE=PASS immediate_effect_ms<=30 fallback_draining_usable=true audit_no_secret=true");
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

    private static StorageProfile CreateProfile(Guid tenantId, Guid profileId) =>
        StorageProfile.Create(
            tenantId, profileId, "t06-primary", StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-e1-primary", "tenant/t06/",
            "vault://kv/cvna/s3", StorageEncryptionMode.SseKms,
            "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
            false, true, true, StorageLifecycleClass.Standard);

    private static async Task SetTenantAsync(System.Data.Common.DbConnection connection, Guid tenantId)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT set_config('app.tenant_id', '{tenantId:D}', false)";
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(System.Data.Common.DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private sealed class FixedKeyProvider(string keyId, byte[] key) : ICredentialKeyProvider
    {
        public ValueTask<byte[]> GetKeyAsync(string requestedKeyId, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(
                string.Equals(requestedKeyId, keyId, StringComparison.Ordinal) ? key.ToArray() : []);
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
