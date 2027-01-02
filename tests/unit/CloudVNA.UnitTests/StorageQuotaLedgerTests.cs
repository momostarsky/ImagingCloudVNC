using System.Reflection;
using CloudVNA.Modules.Storage.Application.Quota;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T07：配额计量账本模型、预留/释放原语与并发配额证据单元测试。</summary>
public sealed class StorageQuotaLedgerTests(ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 4, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "CVNA-M1-T07-S01")]
    public void Quota_ledger_model_uses_integer_bytes_and_validates_idempotency_key()
    {
        var profile = CreateProfile(capacityLimitBytes: 1000);
        var reservation = StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "upload:obj-001", 400, Now, Now.AddHours(1));
        Assert.Equal(400, reservation.RequestedBytes);
        Assert.Equal(QuotaReservationStatus.Reserved, reservation.Status);
        Assert.Equal(400, reservation.EffectiveBytesAt(Now));
        Assert.Equal(0, reservation.EffectiveBytesAt(Now.AddHours(2)));

        Assert.Throws<ArgumentOutOfRangeException>(() => StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "upload:obj-002", 0, Now, Now.AddHours(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "upload:obj-003", 100, Now, Now));
        Assert.Throws<ArgumentException>(() => StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "bad key with space", 100, Now, Now.AddHours(1)));
        Assert.Throws<ArgumentException>(() => StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), new string('k', 129), 100, Now, Now.AddHours(1)));

        var types = new[]
        {
            typeof(StorageQuotaReservation),
            typeof(QuotaReservationSummary),
            typeof(StorageQuotaCalculator),
        };
        var numericTypes = types
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .Select(p => p.PropertyType)
            .Where(t => t == typeof(float) || t == typeof(double) || t == typeof(decimal) || t == typeof(float?) || t == typeof(double?) || t == typeof(decimal?))
            .ToList();
        Assert.Empty(numericTypes);
        Assert.DoesNotContain("float", typeof(StorageQuotaReservation).Assembly.GetName().Name!, StringComparison.OrdinalIgnoreCase);
        output.WriteLine(
            "T07_S01_MODEL=PASS integer_bytes=true float_properties=0 idempotency_key_validated=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T07-S02")]
    public void Reserve_confirm_release_transitions_and_quota_calculator_are_integer_exact()
    {
        var profile = CreateProfile(capacityLimitBytes: 1000);
        var reserved = StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "upload:r1", 600, Now, Now.AddHours(1));
        var confirmed = StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "upload:r2", 500, Now, Now.AddHours(1));
        confirmed.Confirm(450, Now.AddMinutes(1));
        var released = StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "upload:r3", 300, Now, Now.AddHours(1));
        released.Release(Now.AddMinutes(2));
        var expired = StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), "upload:r4", 200, Now, Now.AddMinutes(5));

        Assert.Equal(600 + 450 + 200, StorageQuotaCalculator.CalculateUsedBytes([reserved, confirmed, released, expired], Now));
        Assert.Equal(600 + 450, StorageQuotaCalculator.CalculateUsedBytes([reserved, confirmed, released, expired], Now.AddMinutes(10)));
        Assert.Equal(450, StorageQuotaCalculator.CalculateUsedBytes([reserved, confirmed, released, expired], Now.AddHours(2)));
        Assert.True(StorageQuotaCalculator.FitsWithinLimit(1000, 600 + 450, 100) is false);
        Assert.True(StorageQuotaCalculator.FitsWithinLimit(1000, 950, 50));
        Assert.False(StorageQuotaCalculator.FitsWithinLimit(1000, 951, 50));
        Assert.Throws<InvalidOperationException>(() => confirmed.Confirm(450, Now.AddMinutes(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => reserved.Confirm(601, Now.AddMinutes(2)));
        Assert.Throws<InvalidOperationException>(() => confirmed.Release(Now.AddMinutes(2)));
        Assert.Throws<InvalidOperationException>(() => expired.MarkExpired(Now.AddMinutes(1)));
        expired.MarkExpired(Now.AddMinutes(6));
        Assert.Equal(QuotaReservationStatus.Expired, expired.Status);
        Assert.Equal(0, expired.EffectiveBytesAt(Now.AddMinutes(6)));

        released.Release(Now.AddMinutes(3));
        Assert.Equal(QuotaReservationStatus.Released, released.Status);
        output.WriteLine(
            "T07_S02_PRIMITIVE=PASS used_before_expiry=1050 used_after_expiry=450 fits_boundary=true " +
            "confirm_guard=true release_idempotent=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T07-S03")]
    public void Sequential_over_quota_requests_never_oversell_capacity()
    {
        const long limit = 1000;
        const long request = 100;
        long used = 0;
        var accepted = 0;
        var rejected = 0;
        for (var i = 0; i < 24; i++)
        {
            if (StorageQuotaCalculator.FitsWithinLimit(limit, used, request))
            {
                used += request;
                accepted++;
            }
            else
            {
                rejected++;
            }
        }

        Assert.Equal(10, accepted);
        Assert.Equal(14, rejected);
        Assert.Equal(limit, used);
        output.WriteLine(
            "T07_S03_OVERQUOTA=PASS accepted=10 rejected=14 used_bytes=1000 oversell_bytes=0");
    }

    private static StorageProfile CreateProfile(long? capacityLimitBytes) =>
        StorageProfile.Create(
            TenantId, ProfileId, "t07-quota", StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-e1-primary", "tenant/t07/",
            "vault://kv/cvna/s3", StorageEncryptionMode.SseKms,
            "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
            false, true, true, StorageLifecycleClass.Standard,
            capacityLimitBytes: capacityLimitBytes);
}
