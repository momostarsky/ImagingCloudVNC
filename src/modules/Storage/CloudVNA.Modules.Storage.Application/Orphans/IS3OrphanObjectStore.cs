namespace CloudVNA.Modules.Storage.Application.Orphans;

/// <summary>Orphan GC 所需的受控桶列举与删除能力；实现只允许访问 Profile 授权前缀内的对象。</summary>
public interface IS3OrphanObjectStore
{
    /// <summary>列举指定完整键前缀下的对象页（含完整 Key 与 LastModified）；prefix 为空表示桶根。</summary>
    Task<OrphanObjectPage> ListObjectsAsync(
        string prefix,
        string? continuationToken = null,
        CancellationToken cancellationToken = default);

    /// <summary>删除指定相对键（不含 Profile 前缀）对象；对象不存在时幂等成功。</summary>
    Task DeleteObjectAsync(string objectKey, string? versionId = null, CancellationToken cancellationToken = default);
}

public sealed record OrphanObjectPage(IReadOnlyList<OrphanBucketObject> Objects, string? NextContinuationToken);
