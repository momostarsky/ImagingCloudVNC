using CloudVNA.Modules.Storage.Application.Orphans;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T08：Orphan 候选差集、dry-run 守卫、批次审计与中断恢复单元测试。</summary>
public sealed class StorageOrphanGcTests(ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileA = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private const string Bucket = "cvna-gc-bucket";
    private const string Prefix = "hosp/";

    [Fact]
    [Trait("Requirement", "CVNA-M1-T08-S01")]
    public void Orphan_candidates_exclude_in_grace_referenced_protected_and_out_of_prefix_objects()
    {
        var policy = CreatePolicy(TimeSpan.FromHours(24));
        var orphanOld = Key(Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var orphanBoundary = Key(Guid.Parse("00000000-0000-0000-0000-000000000002"));
        var inGrace = Key(Guid.Parse("00000000-0000-0000-0000-000000000003"));
        var referenced = Key(Guid.Parse("00000000-0000-0000-0000-000000000004"));
        var protectedKey = Key(Guid.Parse("00000000-0000-0000-0000-000000000005"));
        var protectedPrefixKey = Prefix + "exports/batch-1/tmp-object";
        var outsidePrefix = "other/tenants/00000000-0000-0000-0000-000000000006/objects/x";

        var objects = new[]
        {
            new OrphanBucketObject(orphanOld, 100, Now.AddHours(-25)),
            new OrphanBucketObject(orphanBoundary, 200, Now.AddHours(-24)),
            new OrphanBucketObject(inGrace, 300, Now.AddHours(-23)),
            new OrphanBucketObject(referenced, 400, Now.AddHours(-30)),
            new OrphanBucketObject(protectedKey, 500, Now.AddHours(-30)),
            new OrphanBucketObject(protectedPrefixKey, 600, Now.AddHours(-30)),
            new OrphanBucketObject(outsidePrefix, 700, Now.AddHours(-30)),
        };
        var snapshot = new OrphanReferenceSnapshot([referenced], [protectedKey], [Prefix + "exports/"]);

        var selection = OrphanCandidateSelector.Select(policy, objects, snapshot, Now);

        var expected = new[] { orphanBoundary, orphanOld }.OrderBy(key => key, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, selection.Candidates.Select(candidate => candidate.BucketObject.Key).ToArray());
        Assert.Equal(OrphanExclusionReason.WithinGracePeriod, selection.Excluded.Single(item => item.BucketObject.Key == inGrace).Reason);
        Assert.Equal(OrphanExclusionReason.Referenced, selection.Excluded.Single(item => item.BucketObject.Key == referenced).Reason);
        Assert.Equal(OrphanExclusionReason.Protected, selection.Excluded.Single(item => item.BucketObject.Key == protectedKey).Reason);
        Assert.Equal(OrphanExclusionReason.Protected, selection.Excluded.Single(item => item.BucketObject.Key == protectedPrefixKey).Reason);
        Assert.Equal(OrphanExclusionReason.OutsideProfilePrefix, selection.Excluded.Single(item => item.BucketObject.Key == outsidePrefix).Reason);
        Assert.Equal(1, selection.CountExcluded(OrphanExclusionReason.WithinGracePeriod));
        Assert.Equal(1, selection.CountExcluded(OrphanExclusionReason.Referenced));
        Assert.Equal(2, selection.CountExcluded(OrphanExclusionReason.Protected));
        Assert.Equal(1, selection.CountExcluded(OrphanExclusionReason.OutsideProfilePrefix));
        Assert.Equal(Now.AddHours(-24), selection.Cutoff);
        output.WriteLine(
            "T08_S01_CANDIDATES=PASS candidates=2 boundary_selected=true in_grace=1 referenced=1 protected=2 outside=1");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T08-S02")]
    public void Dry_run_report_is_deterministic_and_delete_guard_blocks_protected_or_referenced_objects()
    {
        var policy = CreatePolicy(TimeSpan.FromHours(24));
        var orphan = Key(Guid.Parse("00000000-0000-0000-0000-000000000011"));
        var referenced = Key(Guid.Parse("00000000-0000-0000-0000-000000000012"));
        var protectedKey = Key(Guid.Parse("00000000-0000-0000-0000-000000000013"));
        var inGrace = Key(Guid.Parse("00000000-0000-0000-0000-000000000014"));
        var outside = "other/tenants/00000000-0000-0000-0000-000000000015/objects/x";
        var objects = new[]
        {
            new OrphanBucketObject(orphan, 100, Now.AddHours(-30)),
            new OrphanBucketObject(referenced, 200, Now.AddHours(-30)),
            new OrphanBucketObject(protectedKey, 300, Now.AddHours(-30)),
            new OrphanBucketObject(inGrace, 400, Now.AddHours(-1)),
            new OrphanBucketObject(outside, 500, Now.AddHours(-30)),
        };
        var snapshot = new OrphanReferenceSnapshot([referenced], [protectedKey]);

        var first = OrphanDryRunReport.Create(
            policy, OrphanCandidateSelector.Select(policy, objects, snapshot, Now), Now);
        var second = OrphanDryRunReport.Create(
            policy, OrphanCandidateSelector.Select(policy, objects.Reverse(), snapshot, Now), Now);
        Assert.Equal(first.ToCanonicalJson(), second.ToCanonicalJson());
        Assert.Equal(new[] { orphan }, first.WouldDelete.Select(entry => entry.Key).ToArray());
        Assert.Contains("\"graceSeconds\":86400", first.ToCanonicalJson(), StringComparison.Ordinal);

        var plan = OrphanDeleteGuard.Filter(policy, objects, snapshot, Now);
        Assert.Equal(first.WouldDelete.Select(entry => entry.Key), plan.Allowed.Select(entry => entry.Key));
        Assert.Equal(4, plan.Blocked.Count);
        Assert.Equal("Referenced", plan.Blocked.Single(item => item.Key == referenced).Reason);
        Assert.Equal("Protected", plan.Blocked.Single(item => item.Key == protectedKey).Reason);
        Assert.Equal("WithinGracePeriod", plan.Blocked.Single(item => item.Key == inGrace).Reason);
        Assert.Equal("OutsideProfilePrefix", plan.Blocked.Single(item => item.Key == outside).Reason);
        Assert.Equal(0, plan.Allowed.Count(entry => entry.Key == referenced || entry.Key == protectedKey));
        output.WriteLine(
            "T08_S02_DRYRUN_GUARD=PASS deterministic=true would_delete=1 blocked=4 protected_deleted=0 referenced_deleted=0");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T08-S03")]
    public void Gc_batch_plan_deletes_only_current_dry_run_candidates_and_builds_audit_metadata()
    {
        var policy = CreatePolicy(TimeSpan.FromHours(24));
        var orphanA = Key(Guid.Parse("00000000-0000-0000-0000-000000000021"));
        var orphanB = Key(Guid.Parse("00000000-0000-0000-0000-000000000022"));
        var referenced = Key(Guid.Parse("00000000-0000-0000-0000-000000000023"));
        var protectedKey = Key(Guid.Parse("00000000-0000-0000-0000-000000000024"));
        var inGrace = Key(Guid.Parse("00000000-0000-0000-0000-000000000025"));
        var objects = new[]
        {
            new OrphanBucketObject(orphanA, 10, Now.AddHours(-48)),
            new OrphanBucketObject(orphanB, 20, Now.AddHours(-25)),
            new OrphanBucketObject(referenced, 30, Now.AddHours(-48)),
            new OrphanBucketObject(protectedKey, 40, Now.AddHours(-48)),
            new OrphanBucketObject(inGrace, 50, Now.AddHours(-2)),
        };
        var snapshot = new OrphanReferenceSnapshot([referenced], [protectedKey]);

        var batch = OrphanGcBatch.Plan(policy, objects, snapshot, Now);
        var expected = new[] { orphanA, orphanB }.OrderBy(key => key, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, batch.Report.WouldDelete.Select(entry => entry.Key).ToArray());
        Assert.Equal(expected, batch.DeletePlan.Allowed.Select(entry => entry.Key).ToArray());

        var remaining = objects.Select(item => item.Key).ToHashSet(StringComparer.Ordinal);
        var deleted = new List<string>();
        foreach (var entry in batch.DeletePlan.Allowed)
        {
            Assert.True(remaining.Remove(entry.Key));
            deleted.Add(entry.Key);
        }

        Assert.Equal(new[] { referenced, protectedKey, inGrace }, remaining.OrderBy(key => key, StringComparer.Ordinal).ToArray());
        var batchId = "batch-t08-s03";
        var metadata = OrphanGcBatch.BuildAuditMetadata(
            batchId, policy, batch.Report, deleted, [], batch.DeletePlan.Blocked.Count);
        Assert.Contains("\"batchId\":\"batch-t08-s03\"", metadata, StringComparison.Ordinal);
        Assert.Contains("\"deletedCount\":2", metadata, StringComparison.Ordinal);
        Assert.Contains("\"graceSeconds\":86400", metadata, StringComparison.Ordinal);
        Assert.Contains("\"failedCount\":0", metadata, StringComparison.Ordinal);
        output.WriteLine(
            "T08_S03_BATCH_AUDIT=PASS candidates=2 deleted=2 referenced_kept=true protected_kept=true in_grace_kept=true audit_metadata=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T08-S04")]
    public void Interrupted_gc_batch_resumes_safely_with_zero_misdelete_and_dry_run_consistency()
    {
        var policy = CreatePolicy(TimeSpan.FromHours(24));
        var orphanA = Key(Guid.Parse("00000000-0000-0000-0000-000000000031"));
        var orphanB = Key(Guid.Parse("00000000-0000-0000-0000-000000000032"));
        var referenced = Key(Guid.Parse("00000000-0000-0000-0000-000000000033"));
        var protectedKey = Key(Guid.Parse("00000000-0000-0000-0000-000000000034"));
        var objects = new List<OrphanBucketObject>
        {
            new(orphanA, 10, Now.AddHours(-48)),
            new(orphanB, 20, Now.AddHours(-48)),
            new(referenced, 30, Now.AddHours(-48)),
            new(protectedKey, 40, Now.AddHours(-48)),
        };
        var snapshot = new OrphanReferenceSnapshot([referenced], [protectedKey]);
        var dryRun = OrphanGcBatch.Plan(policy, objects, snapshot, Now);

        var store = objects.ToDictionary(item => item.Key, item => item, StringComparer.Ordinal);
        var firstRun = OrphanGcBatch.Plan(policy, store.Values, snapshot, Now);
        var firstDeleted = new List<string>();
        var failures = new List<OrphanDeleteFailure>();
        foreach (var entry in firstRun.DeletePlan.Allowed)
        {
            if (entry.Key == orphanB)
            {
                failures.Add(new OrphanDeleteFailure(entry.Key, "Timeout", "DeleteObject"));
                continue;
            }

            Assert.True(store.Remove(entry.Key));
            firstDeleted.Add(entry.Key);
        }

        Assert.Single(failures);
        Assert.Equal(orphanB, failures[0].Key);
        Assert.Contains(orphanB, store.Keys);
        Assert.Contains(referenced, store.Keys);
        Assert.Contains(protectedKey, store.Keys);

        var retryRun = OrphanGcBatch.Plan(policy, store.Values, snapshot, Now);
        Assert.Equal(new[] { orphanB }, retryRun.DeletePlan.Allowed.Select(entry => entry.Key).ToArray());
        Assert.Empty(retryRun.DeletePlan.Blocked);
        var retryDeleted = new List<string>();
        foreach (var entry in retryRun.DeletePlan.Allowed)
        {
            Assert.True(store.Remove(entry.Key));
            retryDeleted.Add(entry.Key);
        }

        var totalDeleted = firstDeleted.Concat(retryDeleted).OrderBy(key => key, StringComparer.Ordinal).ToArray();
        Assert.Equal(
            dryRun.Report.WouldDelete.Select(entry => entry.Key).ToArray(),
            totalDeleted);
        Assert.Equal(new[] { referenced, protectedKey }, store.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());
        Assert.Equal(0, totalDeleted.Count(key => key == referenced || key == protectedKey));
        output.WriteLine(
            "T08_S04_FAULT_CONSISTENCY=PASS first_deleted=1 failed=1 retry_deleted=1 dryrun_equal=true misdeleted=0");
    }

    private static OrphanGcPolicy CreatePolicy(TimeSpan gracePeriod) =>
        new(TenantA, ProfileA, Bucket, Prefix, gracePeriod);

    private static string Key(Guid objectId) => ObjectKeyRules.Build(TenantA, objectId, Prefix);
}
