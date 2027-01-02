namespace CloudVNA.Modules.Storage.Application.Orphans;

/// <summary>
/// Orphan 候选与引用差集算法：仅选择位于 Profile 授权前缀内、无 DB 引用、无临时/保留保护、
/// 且最后修改时间早于或等于宽限期截止点（now - grace）的对象；结果按键有序以支持可复核 diff。
/// </summary>
public static class OrphanCandidateSelector
{
    public static OrphanSelectionResult Select(
        OrphanGcPolicy policy,
        IEnumerable<OrphanBucketObject> bucketObjects,
        OrphanReferenceSnapshot references,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(bucketObjects);
        ArgumentNullException.ThrowIfNull(references);

        var cutoff = nowUtc.ToUniversalTime() - policy.GracePeriod;
        var candidates = new List<OrphanCandidate>();
        var excluded = new List<OrphanExcludedObject>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in bucketObjects)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (string.IsNullOrWhiteSpace(item.Key) || !seen.Add(item.Key))
            {
                continue;
            }

            var reason = GetExclusionReason(policy, item, references, cutoff);
            if (reason is null)
            {
                candidates.Add(new OrphanCandidate(item, policy.ToRelativeKey(item.Key)));
            }
            else
            {
                excluded.Add(new OrphanExcludedObject(item, reason.Value));
            }
        }

        candidates.Sort((left, right) => StringComparer.Ordinal.Compare(left.BucketObject.Key, right.BucketObject.Key));
        excluded.Sort((left, right) => StringComparer.Ordinal.Compare(left.BucketObject.Key, right.BucketObject.Key));
        return new OrphanSelectionResult(cutoff, candidates, excluded);
    }

    /// <summary>返回排除原因；null 表示该对象是有效 orphan 候选。判断顺序：前缀→引用→保护→宽限期。</summary>
    public static OrphanExclusionReason? GetExclusionReason(
        OrphanGcPolicy policy,
        OrphanBucketObject item,
        OrphanReferenceSnapshot references,
        DateTimeOffset cutoffUtc)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(references);
        if (!policy.IsWithinAuthorizedPrefix(item.Key))
        {
            return OrphanExclusionReason.OutsideProfilePrefix;
        }

        if (references.IsReferenced(item.Key))
        {
            return OrphanExclusionReason.Referenced;
        }

        if (references.IsProtected(item.Key))
        {
            return OrphanExclusionReason.Protected;
        }

        if (item.LastModified.ToUniversalTime() > cutoffUtc.ToUniversalTime())
        {
            return OrphanExclusionReason.WithinGracePeriod;
        }

        return null;
    }
}
