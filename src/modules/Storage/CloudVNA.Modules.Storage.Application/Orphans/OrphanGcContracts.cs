using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Orphans;

/// <summary>桶内对象摘要（来自受控前缀列举），Key 为完整对象键（含 Profile 前缀）。</summary>
public sealed record OrphanBucketObject(string Key, long SizeBytes, DateTimeOffset LastModified, string? VersionId = null);

/// <summary>Orphan GC 策略：绑定租户/Profile/桶/授权前缀与宽限期；宽限期不得为负。</summary>
public sealed class OrphanGcPolicy
{
    public OrphanGcPolicy(
        Guid tenantId,
        Guid storageProfileId,
        string bucketName,
        string? profileKeyPrefix,
        TimeSpan gracePeriod)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId 不能为空。", nameof(tenantId));
        if (storageProfileId == Guid.Empty) throw new ArgumentException("StorageProfileId 不能为空。", nameof(storageProfileId));
        if (string.IsNullOrWhiteSpace(bucketName)) throw new ArgumentException("BucketName 不能为空。", nameof(bucketName));
        if (gracePeriod < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(gracePeriod), "宽限期不能为负数。");

        TenantId = tenantId;
        StorageProfileId = storageProfileId;
        BucketName = bucketName;
        ProfileKeyPrefix = ObjectKeyRules.NormalizeProfileKeyPrefix(profileKeyPrefix);
        GracePeriod = gracePeriod;
    }

    public Guid TenantId { get; }

    public Guid StorageProfileId { get; }

    public string BucketName { get; }

    /// <summary>规范化后的 Profile 前缀（空串表示整桶授权，否则以单个 '/' 结尾）。</summary>
    public string ProfileKeyPrefix { get; }

    public TimeSpan GracePeriod { get; }

    public bool IsWithinAuthorizedPrefix(string key) =>
        !string.IsNullOrEmpty(key)
        && key.Length > ProfileKeyPrefix.Length
        && key.StartsWith(ProfileKeyPrefix, StringComparison.Ordinal);

    public string ToRelativeKey(string key)
    {
        if (!IsWithinAuthorizedPrefix(key))
        {
            throw new ArgumentException("ObjectKey 不在 Profile 授权前缀内。", nameof(key));
        }

        return key[ProfileKeyPrefix.Length..];
    }
}

/// <summary>
/// 引用快照：DB StorageObject 引用键集合（完整键）、Manifest/导出临时引用或保留保护的精确键与前缀集合。
/// 集合只读冻结；空集合表示无引用/无保护。
/// </summary>
public sealed class OrphanReferenceSnapshot
{
    public OrphanReferenceSnapshot(
        IEnumerable<string> referencedObjectKeys,
        IEnumerable<string>? protectedKeys = null,
        IEnumerable<string>? protectedPrefixes = null)
    {
        ArgumentNullException.ThrowIfNull(referencedObjectKeys);
        ReferencedObjectKeys = referencedObjectKeys
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .ToHashSet(StringComparer.Ordinal);
        ProtectedKeys = (protectedKeys ?? [])
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .ToHashSet(StringComparer.Ordinal);
        ProtectedPrefixes = (protectedPrefixes ?? [])
            .Select(NormalizeProtectedPrefix)
            .Where(prefix => prefix.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(prefix => prefix, StringComparer.Ordinal)
            .ToArray();
    }

    public IReadOnlySet<string> ReferencedObjectKeys { get; }

    public IReadOnlySet<string> ProtectedKeys { get; }

    public IReadOnlyList<string> ProtectedPrefixes { get; }

    public bool IsReferenced(string key) => ReferencedObjectKeys.Contains(key);

    public bool IsProtected(string key) =>
        ProtectedKeys.Contains(key)
        || ProtectedPrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal));

    private static string NormalizeProtectedPrefix(string prefix)
    {
        var trimmed = prefix.Trim();
        if (trimmed.Length == 0 || trimmed.Any(char.IsControl) || trimmed.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("受保护前缀不能为空、不得包含控制字符或 '..'。", nameof(prefix));
        }

        return trimmed.EndsWith('/') ? trimmed : trimmed + "/";
    }
}

public enum OrphanExclusionReason
{
    OutsideProfilePrefix,
    Referenced,
    Protected,
    WithinGracePeriod,
}

public sealed record OrphanCandidate(OrphanBucketObject BucketObject, string RelativeKey);

public sealed record OrphanExcludedObject(OrphanBucketObject BucketObject, OrphanExclusionReason Reason);

public sealed class OrphanSelectionResult
{
    public OrphanSelectionResult(
        DateTimeOffset cutoff,
        IReadOnlyList<OrphanCandidate> candidates,
        IReadOnlyList<OrphanExcludedObject> excluded)
    {
        Cutoff = cutoff;
        Candidates = candidates;
        Excluded = excluded;
    }

    public DateTimeOffset Cutoff { get; }

    public IReadOnlyList<OrphanCandidate> Candidates { get; }

    public IReadOnlyList<OrphanExcludedObject> Excluded { get; }

    public int CountExcluded(OrphanExclusionReason reason) => Excluded.Count(item => item.Reason == reason);
}

public sealed record OrphanDryRunEntry(string Key, string RelativeKey, long SizeBytes, DateTimeOffset LastModified);

public sealed record OrphanBlockedDelete(string Key, string Reason);

public sealed class OrphanDeletePlan
{
    public OrphanDeletePlan(IReadOnlyList<OrphanDryRunEntry> allowed, IReadOnlyList<OrphanBlockedDelete> blocked)
    {
        Allowed = allowed;
        Blocked = blocked;
    }

    public IReadOnlyList<OrphanDryRunEntry> Allowed { get; }

    public IReadOnlyList<OrphanBlockedDelete> Blocked { get; }
}

public sealed record OrphanDeleteFailure(string Key, string ErrorCode, string Message);

public sealed class OrphanGcRequest
{
    public OrphanGcRequest(
        Guid storageProfileId,
        TimeSpan gracePeriod,
        bool dryRun,
        IReadOnlyCollection<string>? protectedKeys = null,
        IReadOnlyCollection<string>? protectedPrefixes = null,
        Guid? actorUserId = null,
        Guid? correlationId = null)
    {
        if (storageProfileId == Guid.Empty) throw new ArgumentException("StorageProfileId 不能为空。", nameof(storageProfileId));
        if (gracePeriod < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(gracePeriod), "宽限期不能为负数。");
        StorageProfileId = storageProfileId;
        GracePeriod = gracePeriod;
        DryRun = dryRun;
        ProtectedKeys = protectedKeys?.ToArray() ?? [];
        ProtectedPrefixes = protectedPrefixes?.ToArray() ?? [];
        ActorUserId = actorUserId;
        CorrelationId = correlationId;
    }

    public Guid StorageProfileId { get; }

    public TimeSpan GracePeriod { get; }

    public bool DryRun { get; }

    public IReadOnlyCollection<string> ProtectedKeys { get; }

    public IReadOnlyCollection<string> ProtectedPrefixes { get; }

    public Guid? ActorUserId { get; }

    public Guid? CorrelationId { get; }
}

public sealed class OrphanGcExecutionResult
{
    public OrphanGcExecutionResult(
        string batchId,
        bool dryRun,
        OrphanDryRunReport dryRunReport,
        IReadOnlyList<string> deletedKeys,
        IReadOnlyList<OrphanDeleteFailure> failures,
        Guid? auditId)
    {
        BatchId = batchId;
        DryRun = dryRun;
        DryRunReport = dryRunReport;
        DeletedKeys = deletedKeys;
        Failures = failures;
        AuditId = auditId;
    }

    public string BatchId { get; }

    public bool DryRun { get; }

    public OrphanDryRunReport DryRunReport { get; }

    public IReadOnlyList<string> DeletedKeys { get; }

    public IReadOnlyList<OrphanDeleteFailure> Failures { get; }

    public Guid? AuditId { get; }
}

/// <summary>Worker 后台任务入口：在已建立的租户上下文（SystemJob）内执行一次 GC 批次。</summary>
public interface IOrphanGcRunner
{
    Task<OrphanGcExecutionResult> RunAsync(OrphanGcRequest request, CancellationToken cancellationToken = default);
}
