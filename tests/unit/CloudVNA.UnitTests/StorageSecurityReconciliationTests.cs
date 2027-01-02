using CloudVNA.Modules.Storage.Application.Orphans;
using CloudVNA.Modules.Storage.Application.Provisioning;
using CloudVNA.Modules.Storage.Application.Reconciliation;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T10：跨租户负向、PG-BYS 对账/恢复、BYOS 开通校验与安全报告证据单元测试。</summary>
public sealed class StorageSecurityReconciliationTests(ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ProfileA = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 16, 0, 0, TimeSpan.Zero);
    private const string Prefix = "hosp/";
    private const string SecretMarker = "RECON-SECRET-NEVER-LEAK-7c6b";

    [Fact]
    [Trait("Requirement", "CVNA-M1-T10-S01")]
    public void Cross_tenant_object_keys_and_profiles_are_rejected_one_hundred_percent()
    {
        var builderA = new ObjectKeyBuilder(TenantA, Prefix);
        var builderB = new ObjectKeyBuilder(TenantB, Prefix);
        var keyB = builderB.Build(Guid.NewGuid());
        var keyA = builderA.Build(Guid.NewGuid());

        var crossTenant = Assert.Throws<ObjectKeyGuardException>(() => builderA.EnsureWithinProfile(keyB));
        Assert.Equal(ObjectKeyErrorCodes.TenantMismatch, crossTenant.ErrorCode);
        Assert.Equal(keyA, builderA.EnsureWithinProfile(keyA));

        var otherPrefixKey = new ObjectKeyBuilder(TenantA, "other/").Build(Guid.NewGuid());
        var outOfProfile = Assert.Throws<ObjectKeyGuardException>(() => builderA.EnsureWithinProfile(otherPrefixKey));
        Assert.Equal(ObjectKeyErrorCodes.OutOfProfile, outOfProfile.ErrorCode);

        var profile = CreateProfile(TenantA);
        var storageObject = StorageObject.Create(
            profile, Guid.NewGuid(), "v1", 10, new string('c', 64), "etag-t10", StorageEncryptionMode.SseKms,
            "alias/cvna-t10", "v1", null, null, Now);
        Assert.Equal(TenantA, storageObject.TenantId);
        Assert.StartsWith($"hosp/tenants/{TenantA:D}/objects/", storageObject.ObjectKey, StringComparison.Ordinal);
        Assert.DoesNotContain(TenantB.ToString("D"), storageObject.ObjectKey, StringComparison.Ordinal);
        var traversal = Assert.Throws<ObjectKeyGuardException>(
            () => new ObjectKeyBuilder(TenantA, Prefix).EnsureWithinProfile("hosp/tenants/../../escape"));
        Assert.Equal(ObjectKeyErrorCodes.InvalidFormat, traversal.ErrorCode);
        output.WriteLine(
            "T10_S01_CROSS_TENANT=PASS tenant_mismatch_rejected=true out_of_profile_rejected=true traversal_rejected=true " +
            "derived_key_tenant_bound=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T10-S02")]
    public void Reconciliation_detects_missing_truncated_corrupted_and_orphan_objects_then_recovers_to_zero_diff()
    {
        var keyHealthy = Key(Guid.Parse("00000000-0000-0000-0000-000000000101"));
        var keyMissing = Key(Guid.Parse("00000000-0000-0000-0000-000000000102"));
        var keyTruncated = Key(Guid.Parse("00000000-0000-0000-0000-000000000103"));
        var keyCorrupted = Key(Guid.Parse("00000000-0000-0000-0000-000000000104"));
        var keyOrphan = Key(Guid.Parse("00000000-0000-0000-0000-000000000105"));
        var shaHealthy = new string('a', 64);
        var shaTruncated = new string('b', 64);
        var shaCorrupted = new string('c', 64);
        var dbRecords = new[]
        {
            new StorageReconciliationRecord(keyHealthy, 100, shaHealthy, "v1"),
            new StorageReconciliationRecord(keyMissing, 200, new string('d', 64), "v1"),
            new StorageReconciliationRecord(keyTruncated, 300, shaTruncated, "v1"),
            new StorageReconciliationRecord(keyCorrupted, 400, shaCorrupted, "v1"),
        };
        var bucket = new[]
        {
            new OrphanBucketObject(keyHealthy, 100, Now.AddHours(-2)),
            new OrphanBucketObject(keyTruncated, 150, Now.AddHours(-2)),
            new OrphanBucketObject(keyCorrupted, 400, Now.AddHours(-2)),
            new OrphanBucketObject(keyOrphan, 50, Now.AddHours(-2)),
        };
        var observed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [keyHealthy] = shaHealthy,
            [keyCorrupted] = new string('e', 64),
        };

        var report = StorageReconciliationPlanner.Reconcile(
            TenantA, ProfileA, "cvna-t10-bucket", dbRecords, bucket, observed, Now);
        Assert.True(report.HasDifferences);
        Assert.Equal("High", report.AlertSeverity);
        Assert.Equal(4, report.Issues.Count);
        Assert.Equal(StorageReconciliationIssueKind.MissingInBucket,
            report.Issues.Single(issue => issue.ObjectKey == keyMissing).Kind);
        Assert.Equal(StorageReconciliationIssueKind.SizeMismatch,
            report.Issues.Single(issue => issue.ObjectKey == keyTruncated).Kind);
        Assert.Equal(StorageReconciliationIssueKind.HashMismatch,
            report.Issues.Single(issue => issue.ObjectKey == keyCorrupted).Kind);
        Assert.Equal(StorageReconciliationIssueKind.OrphanInBucket,
            report.Issues.Single(issue => issue.ObjectKey == keyOrphan).Kind);
        Assert.Equal(report.ToCanonicalJson(), StorageReconciliationPlanner.Reconcile(
            TenantA, ProfileA, "cvna-t10-bucket", dbRecords, bucket.Reverse().ToArray(), observed, Now).ToCanonicalJson());

        var recoveredBucket = new[]
        {
            new OrphanBucketObject(keyHealthy, 100, Now.AddHours(-2)),
            new OrphanBucketObject(keyMissing, 200, Now.AddHours(-2)),
            new OrphanBucketObject(keyTruncated, 300, Now.AddHours(-2)),
            new OrphanBucketObject(keyCorrupted, 400, Now.AddHours(-2)),
        };
        var recoveredObserved = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [keyHealthy] = shaHealthy,
            [keyTruncated] = shaTruncated,
            [keyCorrupted] = shaCorrupted,
        };
        var recovered = StorageReconciliationPlanner.Reconcile(
            TenantA, ProfileA, "cvna-t10-bucket", dbRecords, recoveredBucket, recoveredObserved, Now);
        Assert.False(recovered.HasDifferences);
        Assert.Equal("None", recovered.AlertSeverity);
        Assert.Empty(recovered.Issues);
        Assert.DoesNotContain(SecretMarker, report.ToCanonicalJson(), StringComparison.Ordinal);
        output.WriteLine(
            "T10_S02_RECONCILIATION=PASS detected=4 missing=1 size_mismatch=1 hash_mismatch=1 orphan=1 " +
            "alert=High recovered_diff=0 deterministic=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T10-S03")]
    public void Byos_provisioning_checklist_validates_references_rotation_and_dry_run_default()
    {
        var request = new ByosProvisioningRequest(
            TenantA, ProfileA, "t10-byos", "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1",
            "cvna-t10-byos-bucket", Prefix, "vault://kv/cvna/byos", StorageEncryptionMode.SseKms,
            "alias/cvna-t10", TimeSpan.FromHours(24), TimeSpan.FromHours(24), true);
        var plan = ByosProvisioningChecklist.Build(request);
        Assert.Equal("cvna-t10-byos-bucket", plan.Profile.BucketName);
        Assert.Equal("hosp/", plan.Profile.KeyPrefix);
        Assert.Equal("vault://kv/cvna/byos", plan.Profile.CredentialSecretRef);
        Assert.Equal("alias/cvna-t10", plan.Profile.EncryptionKeyRef);
        Assert.Equal(6, plan.Steps.Count);
        Assert.Contains(plan.Steps, step => step.Contains("dry-run", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, step => step.Contains("轮换", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Steps, step => step.Contains(SecretMarker, StringComparison.Ordinal));

        Assert.Throws<ArgumentOutOfRangeException>(() => ByosProvisioningChecklist.Build(
            request with { CredentialRotationOverlap = TimeSpan.Zero }));
        Assert.Throws<ArgumentException>(() => ByosProvisioningChecklist.Build(
            request with { CleanupDryRunDefault = false }));
        Assert.Throws<ArgumentException>(() => ByosProvisioningChecklist.Build(
            request with { CredentialSecretRef = SecretMarker }));
        Assert.Throws<ArgumentException>(() => ByosProvisioningChecklist.Build(
            request with { ProfileKeyPrefix = "../evil/" }));
        output.WriteLine(
            "T10_S03_PROVISIONING_CHECKLIST=PASS steps=6 dryrun_default_enforced=true rotation_window_validated=true " +
            "secret_ref_required=true prefix_traversal_rejected=true");
    }

    [Fact]
    [Trait("Requirement", "CVNA-M1-T10-S04")]
    public void Security_report_evidence_summary_is_deterministic_redacted_and_hashable()
    {
        var issue = new StorageReconciliationIssue(
            Key(Guid.Parse("00000000-0000-0000-0000-000000000111")),
            StorageReconciliationIssueKind.MissingInBucket,
            "DB 记录存在但 BYOS 对象缺失（db_bytes=10）");
        var report = new StorageReconciliationReport(
            TenantA, ProfileA, "cvna-t10-bucket", Now, [issue]);
        var json = report.ToCanonicalJson();
        Assert.Equal(json, new StorageReconciliationReport(TenantA, ProfileA, "cvna-t10-bucket", Now, [issue]).ToCanonicalJson());
        Assert.Contains("\"schema\":\"cvna-pg-bys-reconciliation:v1\"", json, StringComparison.Ordinal);
        Assert.Contains("\"alertSeverity\":\"High\"", json, StringComparison.Ordinal);
        Assert.Contains("\"hasDifferences\":true", json, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretMarker, json, StringComparison.Ordinal);
        Assert.DoesNotContain("secretAccessKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
        output.WriteLine(
            "T10_S04_REPORT_EVIDENCE=PASS deterministic=true redacted=true schema=cvna-pg-bys-reconciliation:v1 alert=High");
    }

    private static StorageProfile CreateProfile(Guid tenantId) =>
        StorageProfile.Create(
            tenantId, ProfileA, "t10-profile", StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-t10-bucket", Prefix,
            "vault://kv/cvna/t10", StorageEncryptionMode.SseKms, "alias/cvna-t10",
            false, true, true, StorageLifecycleClass.Standard);

    private static string Key(Guid objectId) => ObjectKeyRules.Build(TenantA, objectId, Prefix);
}
