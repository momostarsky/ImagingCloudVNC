using System.Globalization;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Modules.Storage.Application.Quota;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Storage;

/// <summary>
/// 配额预留/确认/释放原子服务：以租户+Profile 事务级咨询锁串行化容量判定，幂等键唯一，
/// 全部按整数字节计量（无浮点运算）。
/// </summary>
public sealed class StorageQuotaService
{
    private readonly CloudVnaDbContext _db;
    private readonly TimeProvider _timeProvider;

    public StorageQuotaService(CloudVnaDbContext db, TimeProvider? timeProvider = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<QuotaReservationSummary> ReserveAsync(
        Guid storageProfileId,
        string reservationKey,
        long requestedBytes,
        TimeSpan? timeToLive = null,
        CancellationToken cancellationToken = default)
    {
        var key = StorageQuotaReservation.ValidateReservationKey(reservationKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedBytes);
        var ttl = timeToLive ?? TimeSpan.FromHours(1);
        if (ttl <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeToLive));
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await LockProfileAsync(storageProfileId, cancellationToken);
        var profile = await _db.StorageProfiles.SingleOrDefaultAsync(
            p => p.Id == storageProfileId, cancellationToken)
            ?? throw new InvalidOperationException("StorageProfile 不存在或不属于当前租户。");
        var existing = await _db.StorageQuotaReservations.SingleOrDefaultAsync(
            r => r.ReservationKey == key, cancellationToken);
        if (existing is not null)
        {
            if (existing.StorageProfileId != storageProfileId || existing.RequestedBytes != requestedBytes)
                throw new InvalidOperationException("幂等键已用于不同的 Profile 或字节数。");
            await transaction.CommitAsync(cancellationToken);
            return ToSummary(existing);
        }

        var now = _timeProvider.GetUtcNow();
        var active = await _db.StorageQuotaReservations.AsNoTracking()
            .Where(r => r.StorageProfileId == storageProfileId
                && (r.Status == QuotaReservationStatus.Confirmed
                    || (r.Status == QuotaReservationStatus.Reserved && r.ExpiresAt > now)))
            .ToListAsync(cancellationToken);
        var used = StorageQuotaCalculator.CalculateUsedBytes(active, now);
        if (profile.CapacityLimitBytes.HasValue
            && !StorageQuotaCalculator.FitsWithinLimit(profile.CapacityLimitBytes.Value, used, requestedBytes))
        {
            throw new StorageQuotaExceededException(profile.CapacityLimitBytes.Value, used, requestedBytes);
        }

        var reservation = StorageQuotaReservation.Create(
            profile, Guid.NewGuid(), key, requestedBytes, now, now.Add(ttl));
        _db.StorageQuotaReservations.Add(reservation);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(reservation);
    }

    public async Task<QuotaReservationSummary> ConfirmAsync(
        Guid storageProfileId,
        string reservationKey,
        long actualBytes,
        CancellationToken cancellationToken = default)
    {
        var key = StorageQuotaReservation.ValidateReservationKey(reservationKey);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await LockProfileAsync(storageProfileId, cancellationToken);
        var reservation = await RequireReservationAsync(storageProfileId, key, cancellationToken);
        if (reservation.Status == QuotaReservationStatus.Confirmed
            && reservation.ConfirmedBytes == actualBytes)
        {
            await transaction.CommitAsync(cancellationToken);
            return ToSummary(reservation);
        }

        reservation.Confirm(actualBytes, _timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(reservation);
    }

    public async Task<QuotaReservationSummary> ReleaseAsync(
        Guid storageProfileId,
        string reservationKey,
        CancellationToken cancellationToken = default)
    {
        var key = StorageQuotaReservation.ValidateReservationKey(reservationKey);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await LockProfileAsync(storageProfileId, cancellationToken);
        var reservation = await RequireReservationAsync(storageProfileId, key, cancellationToken);
        reservation.Release(_timeProvider.GetUtcNow());
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(reservation);
    }

    public async Task<long> GetUsedBytesAsync(Guid storageProfileId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var now = _timeProvider.GetUtcNow();
        var active = await _db.StorageQuotaReservations.AsNoTracking()
            .Where(r => r.StorageProfileId == storageProfileId
                && (r.Status == QuotaReservationStatus.Confirmed
                    || (r.Status == QuotaReservationStatus.Reserved && r.ExpiresAt > now)))
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StorageQuotaCalculator.CalculateUsedBytes(active, now);
    }

    public async Task<QuotaReservationSummary?> GetAsync(
        Guid storageProfileId,
        string reservationKey,
        CancellationToken cancellationToken = default)
    {
        var key = StorageQuotaReservation.ValidateReservationKey(reservationKey);
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var reservation = await _db.StorageQuotaReservations.AsNoTracking().SingleOrDefaultAsync(
            r => r.StorageProfileId == storageProfileId && r.ReservationKey == key, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return reservation is null ? null : ToSummary(reservation);
    }

    private async Task LockProfileAsync(Guid storageProfileId, CancellationToken cancellationToken)
    {
        var tenantId = _db.RequireTenantId();
        var lockKey = string.Create(
            CultureInfo.InvariantCulture, $"storage-quota:{tenantId:D}:{storageProfileId:D}");
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", cancellationToken);
    }

    private async Task<StorageQuotaReservation> RequireReservationAsync(
        Guid storageProfileId,
        string key,
        CancellationToken cancellationToken)
    {
        return await _db.StorageQuotaReservations.SingleOrDefaultAsync(
            r => r.StorageProfileId == storageProfileId && r.ReservationKey == key, cancellationToken)
            ?? throw new InvalidOperationException("配额预留不存在或不属于当前租户。");
    }

    private static QuotaReservationSummary ToSummary(StorageQuotaReservation reservation) =>
        new(
            reservation.Id,
            reservation.StorageProfileId,
            reservation.ReservationKey,
            reservation.RequestedBytes,
            reservation.ConfirmedBytes,
            reservation.Status,
            reservation.CreatedAt,
            reservation.ExpiresAt,
            reservation.ConfirmedAt,
            reservation.ReleasedAt);
}
