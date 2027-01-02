using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CloudVNA.Modules.Storage.Application.Orphans;

/// <summary>dry-run 清单报告：记录授权范围、宽限期截止点、将删除集合与各排除原因计数，可输出确定性 JSON 供比对。</summary>
public sealed class OrphanDryRunReport
{
    private OrphanDryRunReport(
        Guid tenantId,
        Guid storageProfileId,
        string bucketName,
        string profileKeyPrefix,
        TimeSpan gracePeriod,
        DateTimeOffset generatedAtUtc,
        IReadOnlyList<OrphanDryRunEntry> wouldDelete,
        IReadOnlyDictionary<OrphanExclusionReason, int> exclusionCounts)
    {
        TenantId = tenantId;
        StorageProfileId = storageProfileId;
        BucketName = bucketName;
        ProfileKeyPrefix = profileKeyPrefix;
        GracePeriod = gracePeriod;
        GeneratedAtUtc = generatedAtUtc;
        WouldDelete = wouldDelete;
        ExclusionCounts = exclusionCounts;
    }

    public Guid TenantId { get; }

    public Guid StorageProfileId { get; }

    public string BucketName { get; }

    public string ProfileKeyPrefix { get; }

    public TimeSpan GracePeriod { get; }

    public DateTimeOffset GeneratedAtUtc { get; }

    public IReadOnlyList<OrphanDryRunEntry> WouldDelete { get; }

    public IReadOnlyDictionary<OrphanExclusionReason, int> ExclusionCounts { get; }

    public static OrphanDryRunReport Create(
        OrphanGcPolicy policy,
        OrphanSelectionResult selection,
        DateTimeOffset generatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(selection);
        var entries = selection.Candidates
            .Select(candidate => new OrphanDryRunEntry(
                candidate.BucketObject.Key,
                candidate.RelativeKey,
                candidate.BucketObject.SizeBytes,
                candidate.BucketObject.LastModified.ToUniversalTime()))
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .ToArray();
        var counts = Enum.GetValues<OrphanExclusionReason>()
            .ToDictionary(reason => reason, selection.CountExcluded);
        return new OrphanDryRunReport(
            policy.TenantId,
            policy.StorageProfileId,
            policy.BucketName,
            policy.ProfileKeyPrefix,
            policy.GracePeriod,
            generatedAtUtc.ToUniversalTime(),
            entries,
            counts);
    }

    /// <summary>输出确定性 JSON（键序固定、条目按键排序），dry-run 与真实执行清单可直接逐字节比对。</summary>
    public string ToCanonicalJson()
    {
        var builder = new StringBuilder();
        builder.Append("{\"tenantId\":").Append(JsonSerializer.Serialize(TenantId.ToString("D")));
        builder.Append(",\"storageProfileId\":").Append(JsonSerializer.Serialize(StorageProfileId.ToString("D")));
        builder.Append(",\"bucket\":").Append(JsonSerializer.Serialize(BucketName));
        builder.Append(",\"profileKeyPrefix\":").Append(JsonSerializer.Serialize(ProfileKeyPrefix));
        builder.Append(",\"graceSeconds\":")
            .Append(((long)GracePeriod.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        builder.Append(",\"generatedAt\":")
            .Append(JsonSerializer.Serialize(GeneratedAtUtc.ToString("O", CultureInfo.InvariantCulture)));
        builder.Append(",\"wouldDelete\":[");
        for (var index = 0; index < WouldDelete.Count; index++)
        {
            var entry = WouldDelete[index];
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append("{\"key\":").Append(JsonSerializer.Serialize(entry.Key));
            builder.Append(",\"sizeBytes\":").Append(entry.SizeBytes.ToString(CultureInfo.InvariantCulture));
            builder.Append(",\"lastModified\":")
                .Append(JsonSerializer.Serialize(entry.LastModified.ToString("O", CultureInfo.InvariantCulture)));
            builder.Append('}');
        }

        builder.Append("],\"exclusionCounts\":{");
        var reasons = Enum.GetValues<OrphanExclusionReason>()
            .OrderBy(reason => reason.ToString(), StringComparer.Ordinal)
            .ToArray();
        for (var index = 0; index < reasons.Length; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append(JsonSerializer.Serialize(reasons[index].ToString()));
            builder.Append(':');
            builder.Append(ExclusionCounts.TryGetValue(reasons[index], out var count) ? count : 0);
        }

        builder.Append("}}");
        return builder.ToString();
    }
}

/// <summary>
/// 删除守卫：对拟删除清单逐项按当前引用/保护/前缀/宽限期重新判定；
/// 已引用、受保护、宽限期内或越界对象 100% 进入 Blocked，绝不进入 Allowed。
/// </summary>
public static class OrphanDeleteGuard
{
    public static OrphanDeletePlan Filter(
        OrphanGcPolicy policy,
        IEnumerable<OrphanBucketObject> requestedObjects,
        OrphanReferenceSnapshot references,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(requestedObjects);
        ArgumentNullException.ThrowIfNull(references);

        var cutoff = nowUtc.ToUniversalTime() - policy.GracePeriod;
        var allowed = new List<OrphanDryRunEntry>();
        var blocked = new List<OrphanBlockedDelete>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in requestedObjects)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (string.IsNullOrWhiteSpace(item.Key) || !seen.Add(item.Key))
            {
                continue;
            }

            var reason = OrphanCandidateSelector.GetExclusionReason(policy, item, references, cutoff);
            if (reason is null)
            {
                allowed.Add(new OrphanDryRunEntry(
                    item.Key,
                    policy.ToRelativeKey(item.Key),
                    item.SizeBytes,
                    item.LastModified.ToUniversalTime()));
            }
            else
            {
                blocked.Add(new OrphanBlockedDelete(item.Key, reason.Value.ToString()));
            }
        }

        allowed.Sort((left, right) => StringComparer.Ordinal.Compare(left.Key, right.Key));
        blocked.Sort((left, right) => StringComparer.Ordinal.Compare(left.Key, right.Key));
        return new OrphanDeletePlan(allowed, blocked);
    }
}
