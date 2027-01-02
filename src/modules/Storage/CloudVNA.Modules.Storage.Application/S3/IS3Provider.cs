using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.S3;

/// <summary>
/// 绑定到单个 StorageProfile 与一次性解析凭据的 S3 流式适配契约。
/// 实现不得缓存全局客户端或跨租户复用凭据；实例由调用方按请求/凭据版本创建并释放。
/// </summary>
public interface IS3Provider : IAsyncDisposable
{
    string BucketName { get; }

    /// <summary>流式写入对象；ObjectKey 为相对 StorageProfile.KeyPrefix 的键；可通过请求条件实现写一次/乐观并发保护。</summary>
    Task<S3PutResult> PutAsync(S3PutRequest request, CancellationToken cancellationToken = default);

    /// <summary>流式打开对象；对象不存在或指定版本不可用返回 null，不将对象完整读入内存。</summary>
    Task<S3ObjectContent?> GetAsync(
        string objectKey,
        string? versionId = null,
        CancellationToken cancellationToken = default);

    /// <summary>读取对象元数据；对象不存在或指定版本不可用返回 null。</summary>
    Task<S3ObjectInfo?> HeadAsync(
        string objectKey,
        string? versionId = null,
        CancellationToken cancellationToken = default);

    /// <summary>判断对象是否存在；不存在或 404 返回 false。</summary>
    Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default);

    /// <summary>初始化 Multipart 上传会话；返回解析后的完整键与 UploadId。</summary>
    Task<S3MultipartUpload> InitiateMultipartUploadAsync(S3MultipartInitiateRequest request, CancellationToken cancellationToken = default);

    /// <summary>上传单个分片；返回去引号规范化的分片 ETag。</summary>
    Task<S3UploadedPart> UploadPartAsync(S3UploadPartRequest request, CancellationToken cancellationToken = default);

    /// <summary>按上传会话提交有序分片完成 Multipart；返回对象元数据结果。</summary>
    Task<S3PutResult> CompleteMultipartUploadAsync(S3CompleteMultipartRequest request, CancellationToken cancellationToken = default);

    /// <summary>中止 Multipart 上传并清理已上传分片；会话不存在时幂等成功。</summary>
    Task AbortMultipartUploadAsync(string objectKey, string uploadId, CancellationToken cancellationToken = default);

    /// <summary>以固定分片大小流式上传不可重复读取的源流并完成 Multipart；任一步失败先 Abort 再抛错。</summary>
    Task<S3PutResult> PutMultipartAsync(S3MultipartPutRequest request, CancellationToken cancellationToken = default);
}

/// <summary>按 StorageProfile 创建隔离的 S3 Provider；实现不得共享或缓存客户端实例。</summary>
public interface IS3ProviderFactory
{
    IS3Provider Create(
        StorageProfile profile,
        S3ProviderCredentials credentials,
        S3ProviderOptions? options = null);
}

/// <summary>
/// 运行时解析得到的临时 S3 凭据，仅保存在内存中；不序列化、不写日志、不落库。
/// </summary>
public sealed class S3ProviderCredentials
{
    public S3ProviderCredentials(string accessKey, string secretKey, string? sessionToken = null)
    {
        if (string.IsNullOrWhiteSpace(accessKey)) throw new ArgumentException("AccessKey 不能为空。", nameof(accessKey));
        if (string.IsNullOrWhiteSpace(secretKey)) throw new ArgumentException("SecretKey 不能为空。", nameof(secretKey));
        AccessKey = accessKey;
        SecretKey = secretKey;
        SessionToken = string.IsNullOrWhiteSpace(sessionToken) ? null : sessionToken;
    }

    public string AccessKey { get; }

    public string SecretKey { get; }

    public string? SessionToken { get; }

    public override string ToString() => "S3ProviderCredentials(REDACTED)";
}

public sealed class S3PutRequest
{
    public S3PutRequest(
        string objectKey,
        Stream content,
        long contentLength,
        string contentType = "application/octet-stream",
        IReadOnlyDictionary<string, string>? metadata = null,
        S3WriteConditions? conditions = null,
        string? sseKmsKeyId = null)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) throw new ArgumentException("ObjectKey 不能为空。", nameof(objectKey));
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead) throw new ArgumentException("待上传流必须可读。", nameof(content));
        if (contentLength < 0) throw new ArgumentOutOfRangeException(nameof(contentLength), "ContentLength 不能为负数。");
        if (string.IsNullOrWhiteSpace(contentType)) throw new ArgumentException("ContentType 不能为空。", nameof(contentType));

        if (sseKmsKeyId is not null && (string.IsNullOrWhiteSpace(sseKmsKeyId) || sseKmsKeyId.Any(char.IsControl)))
        {
            throw new ArgumentException("SseKmsKeyId 必须是非空且不含控制字符的密钥引用。", nameof(sseKmsKeyId));
        }

        ObjectKey = objectKey;
        Content = content;
        ContentLength = contentLength;
        ContentType = contentType;
        Metadata = metadata is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(metadata, StringComparer.OrdinalIgnoreCase);
        Conditions = conditions;
        SseKmsKeyId = sseKmsKeyId;
    }

    public string ObjectKey { get; }

    public Stream Content { get; }

    public long ContentLength { get; }

    public string ContentType { get; }

    public IReadOnlyDictionary<string, string> Metadata { get; }

    /// <summary>可选条件写约束（If-Match / If-None-Match）；null 表示无条件写。</summary>
    public S3WriteConditions? Conditions { get; }

    /// <summary>非 null 时要求 S3 以 SSE-KMS 写入并绑定该 KMS 密钥引用；null 表示由调用方显式决定。</summary>
    public string? SseKmsKeyId { get; }
}

public sealed record S3PutResult(
    string Key,
    long ContentLength,
    string? ETag,
    string? VersionId);

public sealed record S3ObjectInfo(
    string Key,
    long ContentLength,
    string? ETag,
    string? ContentType,
    string? VersionId,
    IReadOnlyDictionary<string, string> Metadata,
    string? ServerSideEncryption = null,
    string? KmsKeyId = null);

/// <summary>对象读取结果，持有底层响应生命周期；调用方必须释放以归还连接资源。</summary>
public sealed class S3ObjectContent : IAsyncDisposable
{
    private readonly Func<ValueTask> _dispose;
    private int _disposed;

    public S3ObjectContent(S3ObjectInfo info, Stream content, Func<ValueTask> dispose)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(dispose);
        Info = info;
        Content = content;
        _dispose = dispose;
    }

    public S3ObjectInfo Info { get; }

    public Stream Content { get; }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await _dispose();
        }
    }
}
