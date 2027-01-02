namespace CloudVNA.Modules.Storage.Application.S3;

/// <summary>S3 Multipart 分片约束：最小分片 5 MiB、默认分片 8 MiB、最多 10000 片。</summary>
public static class S3MultipartConstraints
{
    public const int MinPartSizeBytes = 5 * 1024 * 1024;

    public const int DefaultPartSizeBytes = 8 * 1024 * 1024;

    public const int MinPartNumber = 1;

    public const int MaxPartNumber = 10000;
}

/// <summary>Multipart 上传会话标识；Key 为组合 StorageProfile.KeyPrefix 后的完整键。</summary>
public sealed record S3MultipartUpload
{
    public S3MultipartUpload(string key, string uploadId)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Key 不能为空。", nameof(key));
        if (string.IsNullOrWhiteSpace(uploadId)) throw new ArgumentException("UploadId 不能为空。", nameof(uploadId));
        Key = key;
        UploadId = uploadId;
    }

    public string Key { get; }

    public string UploadId { get; }
}

public sealed class S3MultipartInitiateRequest
{
    public S3MultipartInitiateRequest(
        string objectKey,
        string contentType = "application/octet-stream",
        IReadOnlyDictionary<string, string>? metadata = null,
        string? sseKmsKeyId = null)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) throw new ArgumentException("ObjectKey 不能为空。", nameof(objectKey));
        if (string.IsNullOrWhiteSpace(contentType)) throw new ArgumentException("ContentType 不能为空。", nameof(contentType));
        if (sseKmsKeyId is not null && (string.IsNullOrWhiteSpace(sseKmsKeyId) || sseKmsKeyId.Any(char.IsControl)))
        {
            throw new ArgumentException("SseKmsKeyId 必须是非空且不含控制字符的密钥引用。", nameof(sseKmsKeyId));
        }

        ObjectKey = objectKey;
        ContentType = contentType;
        Metadata = metadata is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(metadata, StringComparer.OrdinalIgnoreCase);
        SseKmsKeyId = sseKmsKeyId;
    }

    public string ObjectKey { get; }

    public string ContentType { get; }

    public IReadOnlyDictionary<string, string> Metadata { get; }

    public string? SseKmsKeyId { get; }
}

public sealed class S3UploadPartRequest
{
    public S3UploadPartRequest(string objectKey, string uploadId, int partNumber, Stream content, long contentLength)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) throw new ArgumentException("ObjectKey 不能为空。", nameof(objectKey));
        if (string.IsNullOrWhiteSpace(uploadId)) throw new ArgumentException("UploadId 不能为空。", nameof(uploadId));
        if (partNumber < S3MultipartConstraints.MinPartNumber || partNumber > S3MultipartConstraints.MaxPartNumber)
        {
            throw new ArgumentOutOfRangeException(
                nameof(partNumber),
                $"PartNumber 必须在 {S3MultipartConstraints.MinPartNumber}–{S3MultipartConstraints.MaxPartNumber} 之间。");
        }

        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead) throw new ArgumentException("待上传分片流必须可读。", nameof(content));
        if (!content.CanSeek) throw new ArgumentException("单分片流必须可寻址；不可寻址整源流请使用 PutMultipartAsync。", nameof(content));
        if (contentLength < 0) throw new ArgumentOutOfRangeException(nameof(contentLength), "ContentLength 不能为负数。");

        ObjectKey = objectKey;
        UploadId = uploadId;
        PartNumber = partNumber;
        Content = content;
        ContentLength = contentLength;
    }

    public string ObjectKey { get; }

    public string UploadId { get; }

    public int PartNumber { get; }

    public Stream Content { get; }

    public long ContentLength { get; }
}

/// <summary>已上传分片；ETag 为去引号规范化值，提交 Complete 时由实现按 S3 协议还原。</summary>
public sealed record S3UploadedPart
{
    public S3UploadedPart(int partNumber, string eTag)
    {
        if (partNumber < S3MultipartConstraints.MinPartNumber || partNumber > S3MultipartConstraints.MaxPartNumber)
        {
            throw new ArgumentOutOfRangeException(
                nameof(partNumber),
                $"PartNumber 必须在 {S3MultipartConstraints.MinPartNumber}–{S3MultipartConstraints.MaxPartNumber} 之间。");
        }

        if (string.IsNullOrWhiteSpace(eTag)) throw new ArgumentException("ETag 不能为空。", nameof(eTag));
        PartNumber = partNumber;
        ETag = eTag;
    }

    public int PartNumber { get; }

    public string ETag { get; }
}

public sealed class S3CompleteMultipartRequest
{
    public S3CompleteMultipartRequest(
        string objectKey,
        string uploadId,
        IReadOnlyList<S3UploadedPart> parts,
        S3WriteConditions? conditions = null)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) throw new ArgumentException("ObjectKey 不能为空。", nameof(objectKey));
        if (string.IsNullOrWhiteSpace(uploadId)) throw new ArgumentException("UploadId 不能为空。", nameof(uploadId));
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0) throw new ArgumentException("至少需要一个分片。", nameof(parts));
        if (parts.Count > S3MultipartConstraints.MaxPartNumber) throw new ArgumentException("分片数量超过上限。", nameof(parts));

        var copy = new S3UploadedPart[parts.Count];
        for (var i = 0; i < copy.Length; i++)
        {
            var part = parts[i] ?? throw new ArgumentException("分片列表不能包含 null。", nameof(parts));
            if (i > 0 && part.PartNumber <= copy[i - 1].PartNumber)
            {
                throw new ArgumentException("分片 PartNumber 必须升序且不重复。", nameof(parts));
            }

            copy[i] = part;
        }

        ObjectKey = objectKey;
        UploadId = uploadId;
        Parts = copy;
        Conditions = conditions;
    }

    public string ObjectKey { get; }

    public string UploadId { get; }

    public IReadOnlyList<S3UploadedPart> Parts { get; }

    /// <summary>可选条件写约束（在 CompleteMultipartUpload 提交时生效）。</summary>
    public S3WriteConditions? Conditions { get; }
}

public sealed class S3MultipartPutRequest
{
    public S3MultipartPutRequest(
        string objectKey,
        Stream content,
        int partSizeBytes = S3MultipartConstraints.DefaultPartSizeBytes,
        string contentType = "application/octet-stream",
        IReadOnlyDictionary<string, string>? metadata = null,
        S3WriteConditions? conditions = null,
        string? sseKmsKeyId = null)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) throw new ArgumentException("ObjectKey 不能为空。", nameof(objectKey));
        ArgumentNullException.ThrowIfNull(content);
        if (!content.CanRead) throw new ArgumentException("待上传流必须可读。", nameof(content));
        if (partSizeBytes < S3MultipartConstraints.MinPartSizeBytes)
        {
            throw new ArgumentOutOfRangeException(
                nameof(partSizeBytes),
                $"分片大小不能小于 {S3MultipartConstraints.MinPartSizeBytes} 字节（5 MiB）。");
        }

        if (string.IsNullOrWhiteSpace(contentType)) throw new ArgumentException("ContentType 不能为空。", nameof(contentType));
        if (sseKmsKeyId is not null && (string.IsNullOrWhiteSpace(sseKmsKeyId) || sseKmsKeyId.Any(char.IsControl)))
        {
            throw new ArgumentException("SseKmsKeyId 必须是非空且不含控制字符的密钥引用。", nameof(sseKmsKeyId));
        }

        ObjectKey = objectKey;
        Content = content;
        PartSizeBytes = partSizeBytes;
        ContentType = contentType;
        Metadata = metadata is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(metadata, StringComparer.OrdinalIgnoreCase);
        Conditions = conditions;
        SseKmsKeyId = sseKmsKeyId;
    }

    public string ObjectKey { get; }

    public Stream Content { get; }

    public int PartSizeBytes { get; }

    public string ContentType { get; }

    public IReadOnlyDictionary<string, string> Metadata { get; }

    /// <summary>可选条件写约束（在 CompleteMultipartUpload 提交时生效）。</summary>
    public S3WriteConditions? Conditions { get; }

    public string? SseKmsKeyId { get; }
}
