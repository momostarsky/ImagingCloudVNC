using System.Globalization;
using System.Text;
using System.Text.Json;
using CloudVNA.Modules.Storage.Application.Orphans;

namespace CloudVNA.Modules.Storage.Application.Reconciliation;

/// <summary>DB 侧待对账对象记录：ObjectKey 为完整桶键，Sha256 为内容哈希证明。</summary>
public sealed record StorageReconciliationRecord(string ObjectKey, long ByteSize, string Sha256, string ObjectVersionId);

public enum StorageReconciliationIssueKind
{
    MissingInBucket,
    SizeMismatch,
    HashMismatch,
    OrphanInBucket,
}

public sealed record StorageReconciliationIssue(string ObjectKey, StorageReconciliationIssueKind Kind, string Detail);

/// <summary>
/// PG-BYS 对账报告：确定性 JSON 输出（问题按键与类型排序），差异原因可解释；
/// 含缺失/长度不符/哈希不符时产生 High 级告警，仅存在无引用桶对象时为 Medium。
/// </summary>
public sealed class StorageReconciliationReport
{
    public StorageReconciliationReport(
        Guid tenantId,
        Guid storageProfileId,
        string bucketName,
        DateTimeOffset generatedAtUtc,
        IReadOnlyList<StorageReconciliationIssue> issues)
    {
        TenantId = tenantId;
        StorageProfileId = storageProfileId;
        BucketName = bucketName;
        GeneratedAtUtc = generatedAtUtc.ToUniversalTime();
        Issues = issues;
    }

    public Guid TenantId { get; }

    public Guid StorageProfileId { get; }

    public string BucketName { get; }

    public DateTimeOffset GeneratedAtUtc { get; }

    public IReadOnlyList<StorageReconciliationIssue> Issues { get; }

    public bool HasDifferences => Issues.Count > 0;

    public string AlertSeverity => !HasDifferences
        ? "None"
        : Issues.Any(issue => issue.Kind != StorageReconciliationIssueKind.OrphanInBucket)
            ? "High"
            : "Medium";

    public IReadOnlyList<string> AffectedObjectKeys => Issues
        .Select(issue => issue.ObjectKey)
        .Distinct(StringComparer.Ordinal)
        .OrderBy(key => key, StringComparer.Ordinal)
        .ToArray();

    public int Count(StorageReconciliationIssueKind kind) => Issues.Count(issue => issue.Kind == kind);

    public string ToCanonicalJson()
    {
        var builder = new StringBuilder();
        builder.Append("{\"schema\":\"cvna-pg-bys-reconciliation:v1\"");
        builder.Append(",\"tenantId\":").Append(JsonSerializer.Serialize(TenantId.ToString("D")));
        builder.Append(",\"storageProfileId\":").Append(JsonSerializer.Serialize(StorageProfileId.ToString("D")));
        builder.Append(",\"bucket\":").Append(JsonSerializer.Serialize(BucketName));
        builder.Append(",\"generatedAt\":")
            .Append(JsonSerializer.Serialize(GeneratedAtUtc.ToString("O", CultureInfo.InvariantCulture)));
        builder.Append(",\"hasDifferences\":").Append(HasDifferences ? "true" : "false");
        builder.Append(",\"alertSeverity\":").Append(JsonSerializer.Serialize(AlertSeverity));
        builder.Append(",\"issueCounts\":{");
        var kinds = Enum.GetValues<StorageReconciliationIssueKind>()
            .OrderBy(kind => kind.ToString(), StringComparer.Ordinal)
            .ToArray();
        for (var index = 0; index < kinds.Length; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            builder.Append(JsonSerializer.Serialize(kinds[index].ToString())).Append(':').Append(Count(kinds[index]));
        }

        builder.Append("},\"issues\":[");
        var ordered = Issues
            .OrderBy(issue => issue.ObjectKey, StringComparer.Ordinal)
            .ThenBy(issue => issue.Kind.ToString(), StringComparer.Ordinal)
            .ToArray();
        for (var index = 0; index < ordered.Length; index++)
        {
            if (index > 0)
            {
                builder.Append(',');
            }

            var issue = ordered[index];
            builder.Append("{\"objectKey\":").Append(JsonSerializer.Serialize(issue.ObjectKey));
            builder.Append(",\"kind\":").Append(JsonSerializer.Serialize(issue.Kind.ToString()));
            builder.Append(",\"detail\":").Append(JsonSerializer.Serialize(issue.Detail));
            builder.Append('}');
        }

        builder.Append("]}");
        return builder.ToString();
    }
}

/// <summary>PG-BYS 对账算法：比较 DB 记录与 BYOS 列举/Head/抽样哈希观测，产出可解释差异。</summary>
public static class StorageReconciliationPlanner
{
    public static StorageReconciliationReport Reconcile(
        Guid tenantId,
        Guid storageProfileId,
        string bucketName,
        IReadOnlyList<StorageReconciliationRecord> dbRecords,
        IReadOnlyList<OrphanBucketObject> bucketObjects,
        IReadOnlyDictionary<string, string>? observedSha256ByKey,
        DateTimeOffset generatedAtUtc,
        bool reportOrphans = true)
    {
        ArgumentNullException.ThrowIfNull(dbRecords);
        ArgumentNullException.ThrowIfNull(bucketObjects);
        var bucket = bucketObjects
            .GroupBy(item => item.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var issues = new List<StorageReconciliationIssue>();
        var referencedKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in dbRecords.OrderBy(item => item.ObjectKey, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(record.ObjectKey) || !referencedKeys.Add(record.ObjectKey))
            {
                continue;
            }

            if (!bucket.TryGetValue(record.ObjectKey, out var bucketObject))
            {
                issues.Add(new StorageReconciliationIssue(
                    record.ObjectKey,
                    StorageReconciliationIssueKind.MissingInBucket,
                    $"DB 记录存在但 BYOS 对象缺失（db_bytes={record.ByteSize}）"));
                continue;
            }

            if (bucketObject.SizeBytes != record.ByteSize)
            {
                issues.Add(new StorageReconciliationIssue(
                    record.ObjectKey,
                    StorageReconciliationIssueKind.SizeMismatch,
                    $"DB 字节数 {record.ByteSize} 与 BYOS {bucketObject.SizeBytes} 不一致"));
                continue;
            }

            if (observedSha256ByKey is not null
                && observedSha256ByKey.TryGetValue(record.ObjectKey, out var observed)
                && !string.IsNullOrWhiteSpace(observed)
                && !string.Equals(observed, record.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(new StorageReconciliationIssue(
                    record.ObjectKey,
                    StorageReconciliationIssueKind.HashMismatch,
                    "BYOS 抽样读取 SHA-256 与 DB sha256 不一致"));
            }
        }

        if (reportOrphans)
        {
            foreach (var bucketObject in bucketObjects.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                if (!referencedKeys.Contains(bucketObject.Key))
                {
                    issues.Add(new StorageReconciliationIssue(
                        bucketObject.Key,
                        StorageReconciliationIssueKind.OrphanInBucket,
                        $"BYOS 对象无 DB 引用（bucket_bytes={bucketObject.SizeBytes}）"));
                }
            }
        }

        var ordered = issues
            .OrderBy(issue => issue.ObjectKey, StringComparer.Ordinal)
            .ThenBy(issue => issue.Kind.ToString(), StringComparer.Ordinal)
            .ToArray();
        return new StorageReconciliationReport(tenantId, storageProfileId, bucketName, generatedAtUtc, ordered);
    }
}
