using System.Globalization;
using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Provisioning;

public sealed record ByosProvisioningRequest(
    Guid TenantId,
    Guid StorageProfileId,
    string Name,
    string Endpoint,
    string Region,
    string BucketName,
    string? ProfileKeyPrefix,
    string CredentialSecretRef,
    StorageEncryptionMode EncryptionMode,
    string EncryptionKeyRef,
    TimeSpan CredentialRotationOverlap,
    TimeSpan CleanupGracePeriod,
    bool CleanupDryRunDefault);

public sealed class ByosProvisioningPlan
{
    public ByosProvisioningPlan(StorageProfile profile, TimeSpan credentialRotationOverlap, TimeSpan cleanupGracePeriod, IReadOnlyList<string> steps)
    {
        Profile = profile;
        CredentialRotationOverlap = credentialRotationOverlap;
        CleanupGracePeriod = cleanupGracePeriod;
        Steps = steps;
    }

    public StorageProfile Profile { get; }

    public TimeSpan CredentialRotationOverlap { get; }

    public TimeSpan CleanupGracePeriod { get; }

    public IReadOnlyList<string> Steps { get; }
}

/// <summary>
/// BYOS 开通校验与手册步骤生成：复用 StorageProfile 模型校验桶/前缀/凭据引用/加密引用，
/// 强制轮换窗口 (0, 7 天]、清理宽限期非负且首次默认 dry-run；不保存任何明文凭据。
/// </summary>
public static class ByosProvisioningChecklist
{
    public static ByosProvisioningPlan Build(ByosProvisioningRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.CredentialRotationOverlap <= TimeSpan.Zero || request.CredentialRotationOverlap > TimeSpan.FromDays(7))
        {
            throw new ArgumentOutOfRangeException(
                nameof(request), "凭据轮换重叠窗口必须在 (0, 7 天] 内。");
        }

        if (request.CleanupGracePeriod < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "清理宽限期不能为负数。");
        }

        if (!request.CleanupDryRunDefault)
        {
            throw new ArgumentException("Orphan 清理首次开通必须默认 dry-run。", nameof(request));
        }

        var profile = StorageProfile.Create(
            request.TenantId,
            request.StorageProfileId,
            request.Name,
            StorageProviderType.S3,
            request.Endpoint,
            request.Region,
            request.BucketName,
            request.ProfileKeyPrefix ?? string.Empty,
            request.CredentialSecretRef,
            request.EncryptionMode,
            request.EncryptionKeyRef,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);
        var steps = new[]
        {
            $"1. 创建租户独占 Bucket `{profile.BucketName}`（region={profile.Region}）并启用版本控制，禁止与其他租户共用 Bucket 或凭据。",
            $"2. 创建最小权限 IAM 用户/策略：仅允许 Bucket `{profile.BucketName}` 前缀 `{profile.KeyPrefix}` 的 GetObject/PutObject/DeleteObject/ListBucket（禁止 ListAllMyBuckets 与跨桶权限）。",
            $"3. 通过只写接口写入凭据：Secret 引用 `{profile.CredentialSecretRef}`，AccessKey/SecretKey 仅经环境或 Secret Store 注入，绝不落库、落日志或入 Git。",
            $"4. 配置加密：模式 `{profile.EncryptionMode}`，密钥引用 `{profile.EncryptionKeyRef}`；KMS/KEK 权限仅授予所需动作，引用不得为原始密钥材料。",
            string.Create(CultureInfo.InvariantCulture,
                $"5. 凭据轮换：重叠窗口 {request.CredentialRotationOverlap.TotalHours:0.#}h 内新旧凭据并行，完成切换后撤销旧凭据（缓存刷新 ≤30s）。"),
            string.Create(CultureInfo.InvariantCulture,
                $"6. 清理策略：Orphan GC 宽限期 {request.CleanupGracePeriod.TotalHours:0.#}h，首次运行 dry-run 核对清单后再关闭 dry-run 执行真实删除。"),
        };
        return new ByosProvisioningPlan(profile, request.CredentialRotationOverlap, request.CleanupGracePeriod, steps);
    }
}
