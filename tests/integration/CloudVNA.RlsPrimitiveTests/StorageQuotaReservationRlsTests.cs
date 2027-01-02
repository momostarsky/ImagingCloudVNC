using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Storage;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Application.Quota;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M1-T07：配额计量账本、预留/确认/释放原子操作与并发不超卖的真实 PostgreSQL/RLS 验证。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class StorageQuotaReservationRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProfileA = Guid.Parse("a7a7a7a7-1111-4111-8111-111111111111");
    private static readonly Guid ProfileB = Guid.Parse("b7b7b7b7-2222-4222-8222-222222222222");
    private static readonly Guid ProfileB2 = Guid.Parse("c7c7c7c7-3333-4333-8333-333333333333");

    [Fact]
    [Trait("Requirement", "CVNA-M1-T07-S01")]
    public async Task Quota_ledger_schema_rls_idempotency_and_tenant_isolation_are_enforced()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var (membershipB, _) = await fixture.SeedTenantAsync(TenantB);
            await using (var raw = await fixture.OpenAsync("postgres"))
            {
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_tables WHERE schemaname='storage' AND tablename='storage_quota_reservation'"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace " +
                    "WHERE n.nspname='storage' AND c.relname='storage_quota_reservation' AND c.relrowsecurity AND c.relforcerowsecurity"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname='storage' AND tablename='storage_quota_reservation' " +
                    "AND policyname='tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'"));
                Assert.Equal(7, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_constraint c JOIN pg_class t ON t.oid=c.conrelid " +
                    "JOIN pg_namespace n ON n.oid=t.relnamespace WHERE n.nspname='storage' " +
                    "AND t.relname='storage_quota_reservation' AND c.contype='c'"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_indexes WHERE schemaname='storage' AND tablename='storage_quota_reservation' " +
                    "AND indexname='ux_storage_quota_reservation_tenant_key' AND indexdef LIKE 'CREATE UNIQUE INDEX%'"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_constraint WHERE conname='fk_storage_quota_reservation_tenant' AND contype='f'"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_constraint WHERE conname='fk_storage_quota_reservation_profile' AND contype='f'"));
            }

            var clock = new MutableTimeProvider(new DateTimeOffset(2027, 1, 2, 4, 0, 0, TimeSpan.Zero));
            var reservationId = Guid.Empty;
            var accessor = new TenantContextAccessor();
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(accessor);
                context.StorageProfiles.Add(CreateProfile(TenantA, ProfileA, "t07-a", 1000));
                await context.SaveChangesAsync();
                var service = new StorageQuotaService(context, clock);
                var first = await service.ReserveAsync(ProfileA, "upload:idem-001", 300);
                reservationId = first.ReservationId;
                var replay = await service.ReserveAsync(ProfileA, "upload:idem-001", 300);
                Assert.Equal(reservationId, replay.ReservationId);
                Assert.Equal(1, await ScalarLongAsync(await fixture.OpenAsync("postgres"),
                    "SELECT count(*) FROM storage.storage_quota_reservation"));
                var conflict = await Assert.ThrowsAsync<InvalidOperationException>(
                    () => service.ReserveAsync(ProfileA, "upload:idem-001", 301));
                Assert.Contains("幂等键", conflict.Message, StringComparison.Ordinal);
                Assert.Equal(300, await service.GetUsedBytesAsync(ProfileA));
            }

            var accessorB = new TenantContextAccessor();
            using (accessorB.Push(new UserTenantContext(TenantB, Guid.NewGuid(), membershipB, ["storage.admin"])))
            {
                await using var context = CreateContext(accessorB);
                context.StorageProfiles.Add(CreateProfile(TenantB, ProfileB, "t07-b", 1000));
                await context.SaveChangesAsync();
                var service = new StorageQuotaService(context, clock);
                Assert.Null(await service.GetAsync(ProfileB, "upload:idem-001"));
                Assert.Equal(0, await service.GetUsedBytesAsync(ProfileB));
            }

            await using (var rls = await fixture.OpenAsync("cvna_app"))
            {
                await SetTenantAsync(rls, TenantB);
                Assert.Equal(0, await ScalarLongAsync(rls, "SELECT count(*) FROM storage.storage_quota_reservation"));
                await SetTenantAsync(rls, TenantA);
                Assert.Equal(1, await ScalarLongAsync(rls, "SELECT count(*) FROM storage.storage_quota_reservation"));
            }

            output.WriteLine(
                "T07_S01_SCHEMA=PASS checks=7 rls_forced=true idempotent_replay=true conflict_rejected=true " +
                "tenant_isolated=true integer_bytes=true");
        });
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T07-S02")]
    public async Task Reserve_confirm_release_are_atomic_and_reject_over_quota()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var clock = new MutableTimeProvider(new DateTimeOffset(2027, 1, 2, 5, 0, 0, TimeSpan.Zero));
            var accessor = new TenantContextAccessor();
            using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(accessor);
                context.StorageProfiles.Add(CreateProfile(TenantA, ProfileA, "t07-atomic", 1000));
                await context.SaveChangesAsync();
                var service = new StorageQuotaService(context, clock);

                var r1 = await service.ReserveAsync(ProfileA, "upload:r1", 600);
                Assert.Equal(QuotaReservationStatus.Reserved, r1.Status);
                var exceeded = await Assert.ThrowsAsync<StorageQuotaExceededException>(
                    () => service.ReserveAsync(ProfileA, "upload:r2", 500));
                Assert.Equal(1000, exceeded.LimitBytes);
                Assert.Equal(600, exceeded.UsedBytes);
                Assert.Equal(500, exceeded.RequestedBytes);
                Assert.Equal(600, await service.GetUsedBytesAsync(ProfileA));

                var confirmed = await service.ConfirmAsync(ProfileA, "upload:r1", 450);
                Assert.Equal(QuotaReservationStatus.Confirmed, confirmed.Status);
                Assert.Equal(450, confirmed.ConfirmedBytes);
                var confirmReplay = await service.ConfirmAsync(ProfileA, "upload:r1", 450);
                Assert.Equal(confirmed.ReservationId, confirmReplay.ReservationId);
                Assert.Equal(450, await service.GetUsedBytesAsync(ProfileA));
                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => service.ReleaseAsync(ProfileA, "upload:r1"));

                var r2 = await service.ReserveAsync(ProfileA, "upload:r2", 500);
                Assert.Equal(950, await service.GetUsedBytesAsync(ProfileA));
                var released = await service.ReleaseAsync(ProfileA, "upload:r2");
                Assert.Equal(QuotaReservationStatus.Released, released.Status);
                Assert.Equal(450, await service.GetUsedBytesAsync(ProfileA));
                var releasedReplay = await service.ReleaseAsync(ProfileA, "upload:r2");
                Assert.Equal(QuotaReservationStatus.Released, releasedReplay.Status);

                clock.Advance(TimeSpan.FromHours(2));
                var r3 = await service.ReserveAsync(ProfileA, "upload:r3", 550);
                Assert.Equal(QuotaReservationStatus.Reserved, r3.Status);
                Assert.Equal(1000, await service.GetUsedBytesAsync(ProfileA));
                await Assert.ThrowsAsync<StorageQuotaExceededException>(
                    () => service.ReserveAsync(ProfileA, "upload:r4", 1));

                context.StorageProfiles.Add(CreateProfile(TenantA, ProfileB2, "t07-unlimited", null));
                await context.SaveChangesAsync();
                var unlimited = await service.ReserveAsync(ProfileB2, "upload:big", long.MaxValue / 4);
                Assert.Equal(long.MaxValue / 4, unlimited.RequestedBytes);
                Assert.Equal(r2.ReservationId, (await service.GetAsync(ProfileA, "upload:r2"))!.ReservationId);
            }

            output.WriteLine(
                "T07_S02_ATOMIC=PASS over_quota_rejected=true confirm_450=true release_restores=true " +
                "unlimited_profile=true replay_idempotent=true");
        });
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T07-S03")]
    public async Task Concurrent_reservations_never_oversell_and_idempotent_key_creates_single_row()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            var clock = new MutableTimeProvider(new DateTimeOffset(2027, 1, 2, 6, 0, 0, TimeSpan.Zero));
            var setupAccessor = new TenantContextAccessor();
            using (setupAccessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var setupContext = CreateContext(setupAccessor);
                setupContext.StorageProfiles.Add(CreateProfile(TenantA, ProfileA, "t07-race", 1000));
                setupContext.StorageProfiles.Add(CreateProfile(TenantA, ProfileB2, "t07-idem", 1000));
                await setupContext.SaveChangesAsync();
            }

            var attempts = await Task.WhenAll(Enumerable.Range(0, 24).Select(async i =>
            {
                var accessor = new TenantContextAccessor();
                using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
                {
                    await using var context = CreateContext(accessor);
                    var service = new StorageQuotaService(context, clock);
                    try
                    {
                        var summary = await service.ReserveAsync(ProfileA, $"upload:race-{i:D2}", 100);
                        return (Summary: summary, Exceeded: (StorageQuotaExceededException?)null, Error: (Exception?)null);
                    }
                    catch (StorageQuotaExceededException exception)
                    {
                        return (Summary: (QuotaReservationSummary?)null, Exceeded: exception, Error: (Exception?)null);
                    }
                    catch (Exception exception)
                    {
                        return (Summary: (QuotaReservationSummary?)null, Exceeded: (StorageQuotaExceededException?)null, Error: exception);
                    }
                }
            }));
            Assert.All(attempts, attempt => Assert.Null(attempt.Error));
            var accepted = attempts.Where(a => a.Summary is not null).Select(a => a.Summary!).ToList();
            var rejected = attempts.Where(a => a.Exceeded is not null).Select(a => a.Exceeded!).ToList();
            Assert.Equal(10, accepted.Count);
            Assert.Equal(14, rejected.Count);
            Assert.All(rejected, exception => Assert.Equal(1000, exception.LimitBytes));
            Assert.Equal(1000, accepted.Sum(a => a.RequestedBytes));
            Assert.Equal(10, accepted.Select(a => a.ReservationKey).Distinct().Count());

            long used;
            var readAccessor = new TenantContextAccessor();
            using (readAccessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
            {
                await using var context = CreateContext(readAccessor);
                var service = new StorageQuotaService(context, clock);
                used = await service.GetUsedBytesAsync(ProfileA);
                Assert.Equal(1000, used);
                var released = await service.ReleaseAsync(ProfileA, accepted[0].ReservationKey);
                Assert.Equal(QuotaReservationStatus.Released, released.Status);
                Assert.Equal(900, await service.GetUsedBytesAsync(ProfileA));
                var retry = await service.ReserveAsync(ProfileA, "upload:after-release", 100);
                Assert.Equal(QuotaReservationStatus.Reserved, retry.Status);
                Assert.Equal(1000, await service.GetUsedBytesAsync(ProfileA));
            }

            var duplicateAttempts = await Task.WhenAll(Enumerable.Range(0, 16).Select(async _ =>
            {
                var accessor = new TenantContextAccessor();
                using (accessor.Push(new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["storage.admin"])))
                {
                    await using var context = CreateContext(accessor);
                    var service = new StorageQuotaService(context, clock);
                    return await service.ReserveAsync(ProfileB2, "upload:idem-race", 500);
                }
            }));
            Assert.Single(duplicateAttempts.Select(s => s.ReservationId).Distinct());
            await using (var raw = await fixture.OpenAsync("postgres"))
            {
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM storage.storage_quota_reservation WHERE reservation_key='upload:idem-race'"));
                Assert.Equal(11, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM storage.storage_quota_reservation WHERE storage_profile_id='" + ProfileA + "'"));
            }

            output.WriteLine(
                "T07_S03_CONCURRENCY=PASS attempts=24 accepted=10 rejected=14 used_bytes=1000 oversell_bytes=0 " +
                "idempotent_parallel=16/1 retry_after_release=true");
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

    private static StorageProfile CreateProfile(Guid tenantId, Guid profileId, string name, long? capacity) =>
        StorageProfile.Create(
            tenantId, profileId, name, StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-e1-primary", "tenant/t07/",
            "vault://kv/cvna/s3", StorageEncryptionMode.SseKms,
            "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
            false, true, true, StorageLifecycleClass.Standard, capacityLimitBytes: capacity);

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

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }
}
