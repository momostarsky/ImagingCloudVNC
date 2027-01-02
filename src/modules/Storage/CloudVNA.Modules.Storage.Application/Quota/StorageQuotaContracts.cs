using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Quota;

/// <summary>配额预留元数据返回模型：全部为整数类型，不含浮点字段。</summary>
public sealed record QuotaReservationSummary(
    Guid ReservationId,
    Guid StorageProfileId,
    string ReservationKey,
    long RequestedBytes,
    long? ConfirmedBytes,
    QuotaReservationStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? ReleasedAt);

/// <summary>配额不足异常：记录整数口径的限额、已用与请求字节，便于审计与告警。</summary>
public sealed class StorageQuotaExceededException : Exception
{
    public StorageQuotaExceededException(long limitBytes, long usedBytes, long requestedBytes)
        : base($"存储配额不足：limit={limitBytes}, used={usedBytes}, requested={requestedBytes}。")
    {
        LimitBytes = limitBytes;
        UsedBytes = usedBytes;
        RequestedBytes = requestedBytes;
    }

    public long LimitBytes { get; }

    public long UsedBytes { get; }

    public long RequestedBytes { get; }
}

/// <summary>整数配额计算纯函数：按当前时间计算有效占用字节，过期/释放预留不占用配额。</summary>
public static class StorageQuotaCalculator
{
    public static long CalculateUsedBytes(IEnumerable<StorageQuotaReservation> reservations, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reservations);
        long total = 0;
        foreach (var reservation in reservations)
        {
            checked
            {
                total += reservation.EffectiveBytesAt(now);
            }
        }

        return total;
    }

    public static bool FitsWithinLimit(long limitBytes, long usedBytes, long requestedBytes)
    {
        if (limitBytes < 0) throw new ArgumentOutOfRangeException(nameof(limitBytes));
        if (usedBytes < 0) throw new ArgumentOutOfRangeException(nameof(usedBytes));
        if (requestedBytes <= 0) throw new ArgumentOutOfRangeException(nameof(requestedBytes));
        return requestedBytes <= limitBytes - usedBytes;
    }
}
