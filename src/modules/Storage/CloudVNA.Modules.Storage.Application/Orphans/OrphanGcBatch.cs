using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CloudVNA.Modules.Storage.Application.Orphans;

public sealed class OrphanGcBatchPlan
{
    public OrphanGcBatchPlan(OrphanDryRunReport report, OrphanDeletePlan deletePlan)
    {
        Report = report;
        DeletePlan = deletePlan;
    }

    public OrphanDryRunReport Report { get; }

    public OrphanDeletePlan DeletePlan { get; }
}

/// <summary>GC 批次计划与审计元数据构造：保证 dry-run 清单与真实删除允许集合逐键一致。</summary>
public static class OrphanGcBatch
{
    public static OrphanGcBatchPlan Plan(
        OrphanGcPolicy policy,
        IEnumerable<OrphanBucketObject> bucketObjects,
        OrphanReferenceSnapshot references,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(bucketObjects);
        ArgumentNullException.ThrowIfNull(references);
        var materialized = bucketObjects.ToArray();
        var selection = OrphanCandidateSelector.Select(policy, materialized, references, nowUtc);
        var report = OrphanDryRunReport.Create(policy, selection, nowUtc);
        var deletePlan = OrphanDeleteGuard.Filter(
            policy,
            selection.Candidates.Select(candidate => candidate.BucketObject),
            references,
            nowUtc);
        if (!report.WouldDelete.Select(entry => entry.Key)
            .SequenceEqual(deletePlan.Allowed.Select(entry => entry.Key), StringComparer.Ordinal))
        {
            throw new InvalidOperationException("dry-run 清单与删除守卫允许集合不一致。");
        }

        return new OrphanGcBatchPlan(report, deletePlan);
    }

    public static string BuildAuditMetadata(
        string batchId,
        OrphanGcPolicy policy,
        OrphanDryRunReport report,
        IReadOnlyList<string> deletedKeys,
        IReadOnlyList<OrphanDeleteFailure> failures,
        int planBlockedCount)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(deletedKeys);
        ArgumentNullException.ThrowIfNull(failures);
        var builder = new StringBuilder();
        builder.Append("{\"batchId\":").Append(JsonSerializer.Serialize(batchId));
        builder.Append(",\"bucket\":").Append(JsonSerializer.Serialize(policy.BucketName));
        builder.Append(",\"profileKeyPrefix\":").Append(JsonSerializer.Serialize(policy.ProfileKeyPrefix));
        builder.Append(",\"graceSeconds\":")
            .Append(((long)policy.GracePeriod.TotalSeconds).ToString(CultureInfo.InvariantCulture));
        builder.Append(",\"candidateCount\":").Append(report.WouldDelete.Count);
        builder.Append(",\"deletedCount\":").Append(deletedKeys.Count);
        builder.Append(",\"failedCount\":").Append(failures.Count);
        builder.Append(",\"planBlockedCount\":").Append(planBlockedCount);
        builder.Append(",\"deletedKeys\":[");
        for (var index = 0; index < deletedKeys.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append(JsonSerializer.Serialize(deletedKeys[index]));
        }

        builder.Append("],\"failedKeys\":[");
        for (var index = 0; index < failures.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append(JsonSerializer.Serialize(failures[index].Key));
        }

        builder.Append("]}");
        return builder.ToString();
    }
}
