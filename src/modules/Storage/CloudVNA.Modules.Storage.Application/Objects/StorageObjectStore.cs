using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Objects;

/// <summary>Storage 对象写入/定点读取的稳定错误码；调用方据此映射 HTTP 状态而不解析消息文本。</summary>
public static class StorageObjectStoreErrorCodes
{
    public const string Conflict = "STORAGE_OBJECT_CONFLICT";
    public const string IntegrityMismatch = "STORAGE_OBJECT_INTEGRITY_MISMATCH";
}

/// <summary>对象不可变保护或完整性校验失败异常；不携带对象字节或敏感元数据。</summary>
public sealed class StorageObjectStoreException : Exception
{
    public StorageObjectStoreException(string errorCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}

/// <summary>Provider 未启用版本控制（未返回 VersionId）时使用的内部固定版本标识。</summary>
public static class StorageObjectVersionIds
{
    public const string InternalFixedV1 = "internal-fixed-v1";

    public static bool IsInternalFixed(string versionId) =>
        versionId.StartsWith("internal-fixed-", StringComparison.Ordinal);
}

/// <summary>定点读取结果：持有 Provider 响应生命周期，流读完时按元数据 SHA-256/长度校验。</summary>
public sealed class StorageObjectReadResult : IAsyncDisposable
{
    private readonly S3ObjectContent _source;
    private readonly Sha256VerifyingReadStream _verifyingStream;
    private int _disposed;

    public StorageObjectReadResult(StorageObject metadata, S3ObjectContent source, Sha256VerifyingReadStream verifyingStream)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(verifyingStream);
        Metadata = metadata;
        _source = source;
        _verifyingStream = verifyingStream;
        Content = verifyingStream;
    }

    public StorageObject Metadata { get; }

    public S3ObjectInfo Info => _source.Info;

    public Stream Content { get; }

    /// <summary>完整读取到流末尾并通过 SHA-256 与字节长度校验后为 true。</summary>
    public bool IntegrityVerified => _verifyingStream.IsVerified;

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await _verifyingStream.DisposeAsync();
            await _source.DisposeAsync();
        }
    }
}

/// <summary>
/// 不可变对象写入与版本固定读取服务：
/// 写入始终使用 If-None-Match: * 防止覆盖；SHA-256 仅来自流式计算字节，绝不使用 Provider ETag 代填；
/// 读取传入元数据固定的 ObjectVersionId 并把指定版本与字节哈希一并校验。
/// </summary>
public sealed class StorageObjectStore
{
    private readonly TimeProvider _timeProvider;

    public StorageObjectStore(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<StorageObject> WriteOnceAsync(
        StorageProfile profile,
        IS3Provider provider,
        Guid objectId,
        Stream content,
        long contentLength,
        string contentType,
        StorageEncryptionMode encryptionMode,
        string encryptionKeyId,
        string encryptionAlgVersion,
        string? nonce,
        string? tag,
        string? declaredSha256 = null,
        IReadOnlyDictionary<string, string>? metadata = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(content);
        if (objectId == Guid.Empty)
        {
            throw new ArgumentException("ObjectId 不能为空。", nameof(objectId));
        }

        if (contentLength < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(contentLength), "ContentLength 不能为负数。");
        }

        var expectedSha256 = declaredSha256 is null ? null : NormalizeDeclaredSha256(declaredSha256);
        var relativeKey = RelativeKey(profile.TenantId, objectId);

        var hashingStream = new Sha256ReadStream(content, leaveOpen: true);
        S3PutResult result;
        string sha256;
        try
        {
            try
            {
                result = await provider.PutAsync(
                    new S3PutRequest(
                        relativeKey,
                        hashingStream,
                        contentLength,
                        contentType,
                        metadata,
                        S3WriteConditions.WriteOnce),
                    cancellationToken);
            }
            catch (S3ProviderException exception) when (exception.Category == S3ErrorCategory.Conflict)
            {
                throw new StorageObjectStoreException(
                    StorageObjectStoreErrorCodes.Conflict,
                    "目标 ObjectKey 已存在，拒绝覆盖已提交对象。",
                    exception);
            }

            if (hashingStream.BytesRead != contentLength)
            {
                throw new StorageObjectStoreException(
                    StorageObjectStoreErrorCodes.IntegrityMismatch,
                    $"上传读取字节数与声明长度不一致（声明 {contentLength}，实际 {hashingStream.BytesRead}）。");
            }

            sha256 = hashingStream.GetDigestHex();
        }
        finally
        {
            hashingStream.DisposeHash();
        }

        if (expectedSha256 is not null && !string.Equals(sha256, expectedSha256, StringComparison.Ordinal))
        {
            throw new StorageObjectStoreException(
                StorageObjectStoreErrorCodes.IntegrityMismatch,
                "流式 SHA-256 与调用方声明摘要不一致。");
        }

        if (string.IsNullOrWhiteSpace(result.ETag))
        {
            throw new InvalidOperationException("S3 Put 响应缺少 ETag，无法记录对象版本元数据。");
        }

        var objectVersionId = string.IsNullOrWhiteSpace(result.VersionId)
            || string.Equals(result.VersionId, "null", StringComparison.Ordinal)
            ? StorageObjectVersionIds.InternalFixedV1
            : result.VersionId;

        return StorageObject.Create(
            profile,
            objectId,
            objectVersionId,
            contentLength,
            sha256,
            result.ETag,
            encryptionMode,
            encryptionKeyId,
            encryptionAlgVersion,
            nonce,
            tag,
            _timeProvider.GetUtcNow());
    }

    /// <summary>
    /// 按元数据固定的 ObjectVersionId 读取对象；版本缺失或为 DeleteMarker 返回 null。
    /// 读取流在 EOF 时校验字节长度与 SHA-256，不匹配抛出 IntegrityMismatch。
    /// </summary>
    public async Task<StorageObjectReadResult?> OpenFixedVersionAsync(
        StorageObject metadata,
        IS3Provider provider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(provider);

        var relativeKey = RelativeKey(metadata.TenantId, metadata.Id);
        if (!string.Equals(metadata.ObjectKey, relativeKey, StringComparison.Ordinal)
            && !metadata.ObjectKey.EndsWith("/" + relativeKey, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("StorageObject 元数据中的 ObjectKey 与 TenantId/Id 不一致。");
        }

        if (StorageObjectVersionIds.IsInternalFixed(metadata.ObjectVersionId))
        {
            var head = await provider.HeadAsync(relativeKey, versionId: null, cancellationToken);
            if (head is null)
            {
                return null;
            }

            EnsureInfoMatches(metadata, head);
        }

        var providerVersionId = StorageObjectVersionIds.IsInternalFixed(metadata.ObjectVersionId)
            ? null
            : metadata.ObjectVersionId;

        S3ObjectContent? source;
        try
        {
            source = await provider.GetAsync(relativeKey, providerVersionId, cancellationToken);
        }
        catch (S3ProviderException exception) when (exception.Category == S3ErrorCategory.NotFound)
        {
            source = null;
        }

        if (source is null)
        {
            return null;
        }

        try
        {
            EnsureInfoMatches(metadata, source.Info);
            var verifyingStream = new Sha256VerifyingReadStream(
                source.Content,
                metadata.Sha256,
                metadata.ByteSize,
                leaveOpen: true);
            return new StorageObjectReadResult(metadata, source, verifyingStream);
        }
        catch
        {
            await source.DisposeAsync();
            throw;
        }
    }

    private static string RelativeKey(Guid tenantId, Guid objectId) =>
        $"tenants/{tenantId:D}/objects/{objectId:D}";

    private static void EnsureInfoMatches(StorageObject metadata, S3ObjectInfo info)
    {
        if (info.ContentLength != metadata.ByteSize)
        {
            throw new StorageObjectStoreException(
                StorageObjectStoreErrorCodes.IntegrityMismatch,
                $"对象长度与已提交元数据不一致（元数据 {metadata.ByteSize}，读取 {info.ContentLength}）。");
        }

        if (!string.IsNullOrWhiteSpace(info.ETag)
            && !string.Equals(NormalizeETag(info.ETag), metadata.ETag, StringComparison.Ordinal))
        {
            throw new StorageObjectStoreException(
                StorageObjectStoreErrorCodes.IntegrityMismatch,
                "读取对象的 ETag 与已提交元数据不一致，固定版本已被改变。");
        }
    }

    private static string NormalizeDeclaredSha256(string declaredSha256)
    {
        var normalized = declaredSha256.Trim().ToLowerInvariant();
        if (normalized.Length != 64 || normalized.Any(c => !Uri.IsHexDigit(c)))
        {
            throw new ArgumentException("声明 SHA-256 必须为 64 位十六进制字符串。", nameof(declaredSha256));
        }

        return normalized;
    }

    private static string NormalizeETag(string etag)
    {
        var trimmed = etag.Trim();
        return trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"'
            ? trimmed[1..^1]
            : trimmed;
    }
}
