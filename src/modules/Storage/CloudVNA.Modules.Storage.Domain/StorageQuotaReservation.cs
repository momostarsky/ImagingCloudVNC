using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Storage.Domain;

/// <summary>配额预留状态：Reserved（占用中）、Confirmed（已确认实际字节）、Released（释放）、Expired（过期）。</summary>
public enum QuotaReservationStatus
{
    Reserved,
    Confirmed,
    Released,
    Expired,
}

/// <summary>
/// 配额计量与预留账本实体：全部使用整数字节（long），不使用浮点计量；幂等键唯一。
/// </summary>
public sealed class StorageQuotaReservation : TenantScopedEntity
{
    public const int MaxReservationKeyLength = 128;

    private StorageQuotaReservation()
    {
    }

    private StorageQuotaReservation(
        Guid tenantId,
        Guid id,
        Guid storageProfileId,
        string reservationKey,
        long requestedBytes,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
        : base(tenantId)
    {
        Id = id;
        StorageProfileId = storageProfileId;
        ReservationKey = reservationKey;
        RequestedBytes = requestedBytes;
        Status = QuotaReservationStatus.Reserved;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid Id { get; private set; }

    public Guid StorageProfileId { get; private set; }

    public string ReservationKey { get; private set; } = string.Empty;

    public long RequestedBytes { get; private set; }

    public long? ConfirmedBytes { get; private set; }

    public QuotaReservationStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public DateTimeOffset? ReleasedAt { get; private set; }

    public static string ValidateReservationKey(string reservationKey)
    {
        if (string.IsNullOrWhiteSpace(reservationKey)
            || reservationKey.Length > MaxReservationKeyLength
            || !reservationKey.All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '_' or '-'))
        {
            throw new ArgumentException("ReservationKey 必须为 1..128 位 [A-Za-z0-9:_-]。", nameof(reservationKey));
        }

        return reservationKey;
    }

    public static StorageQuotaReservation Create(
        StorageProfile profile,
        Guid id,
        string reservationKey,
        long requestedBytes,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (id == Guid.Empty) throw new ArgumentException("预留 Id 不能为空。", nameof(id));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedBytes);
        var key = ValidateReservationKey(reservationKey);
        var created = createdAt.ToUniversalTime();
        var expires = expiresAt.ToUniversalTime();
        if (expires <= created) throw new ArgumentOutOfRangeException(nameof(expiresAt), "过期时间必须晚于创建时间。");
        return new StorageQuotaReservation(profile.TenantId, id, profile.Id, key, requestedBytes, created, expires);
    }

    public void Confirm(long actualBytes, DateTimeOffset confirmedAt)
    {
        if (Status != QuotaReservationStatus.Reserved)
            throw new InvalidOperationException("只有 Reserved 预留可以确认。");
        if (actualBytes <= 0 || actualBytes > RequestedBytes)
            throw new ArgumentOutOfRangeException(nameof(actualBytes), "确认字节数必须在 (0, RequestedBytes] 内。");
        if (confirmedAt.ToUniversalTime() >= ExpiresAt)
            throw new InvalidOperationException("预留已过期，不能确认。");
        ConfirmedBytes = actualBytes;
        ConfirmedAt = confirmedAt.ToUniversalTime();
        Status = QuotaReservationStatus.Confirmed;
    }

    public void Release(DateTimeOffset releasedAt)
    {
        if (Status == QuotaReservationStatus.Released) return;
        if (Status != QuotaReservationStatus.Reserved)
            throw new InvalidOperationException("只有 Reserved 预留可以释放。");
        Status = QuotaReservationStatus.Released;
        ReleasedAt = releasedAt.ToUniversalTime();
    }

    public void MarkExpired(DateTimeOffset at)
    {
        if (Status != QuotaReservationStatus.Reserved)
            throw new InvalidOperationException("只有 Reserved 预留可以标记过期。");
        if (at.ToUniversalTime() < ExpiresAt)
            throw new InvalidOperationException("预留尚未到期。");
        Status = QuotaReservationStatus.Expired;
    }

    public bool IsActiveAt(DateTimeOffset now) =>
        Status == QuotaReservationStatus.Confirmed
        || (Status == QuotaReservationStatus.Reserved && ExpiresAt > now.ToUniversalTime());

    public long EffectiveBytesAt(DateTimeOffset now)
    {
        if (!IsActiveAt(now)) return 0;
        return Status == QuotaReservationStatus.Confirmed ? ConfirmedBytes ?? RequestedBytes : RequestedBytes;
    }
}
