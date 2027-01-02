using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Encryption;

public enum StorageKmsErrorCategory { PermissionDenied, KeyNotFound, KeyUnavailable, KeyInvalid, SseNotApplied, KeyMismatch }

public static class StorageKmsErrorCodes
{
    public const string PermissionDenied = "STORAGE_KMS_PERMISSION_DENIED";
    public const string KeyNotFound = "STORAGE_KMS_KEY_NOT_FOUND";
    public const string KeyUnavailable = "STORAGE_KMS_KEY_UNAVAILABLE";
    public const string KeyInvalid = "STORAGE_KMS_KEY_INVALID";
    public const string SseNotApplied = "STORAGE_KMS_SSE_NOT_APPLIED";
    public const string KeyMismatch = "STORAGE_KMS_KEY_MISMATCH";
}

public sealed class StorageKmsException : Exception
{
    public StorageKmsException(
        string errorCode, StorageKmsErrorCategory category, string operation,
        string? detailCode = null, Exception? innerException = null)
        : base($"SSE-KMS 操作 {operation} 被拒绝：{category}（Code={detailCode ?? errorCode}）。", innerException)
    {
        if (string.IsNullOrWhiteSpace(errorCode) || string.IsNullOrWhiteSpace(operation)) throw new ArgumentException("ErrorCode 与 Operation 不能为空。");
        ErrorCode = errorCode;
        Category = category;
        Operation = operation;
        DetailCode = detailCode;
    }

    public string ErrorCode { get; }
    public StorageKmsErrorCategory Category { get; }
    public string Operation { get; }
    public string? DetailCode { get; }
    public bool Retryable => false;
}

public static class StorageKmsErrors
{
    public static StorageKmsException? TryMap(S3ProviderException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var category = exception.Category switch
        {
            S3ErrorCategory.KmsAccessDenied => StorageKmsErrorCategory.PermissionDenied,
            S3ErrorCategory.KmsKeyNotFound => StorageKmsErrorCategory.KeyNotFound,
            S3ErrorCategory.KmsKeyUnavailable => StorageKmsErrorCategory.KeyUnavailable,
            S3ErrorCategory.KmsKeyInvalid => StorageKmsErrorCategory.KeyInvalid,
            _ => (StorageKmsErrorCategory?)null,
        };
        var code = exception.ErrorCode;
        if (category is null)
        {
            if (code is null || !code.StartsWith("KMS.", StringComparison.OrdinalIgnoreCase)) return null;
            category = code.Contains("AccessDenied", StringComparison.OrdinalIgnoreCase) || code.Contains("Authorization", StringComparison.OrdinalIgnoreCase)
                ? StorageKmsErrorCategory.PermissionDenied : code.Contains("NotFound", StringComparison.OrdinalIgnoreCase)
                    ? StorageKmsErrorCategory.KeyNotFound : code.Contains("InvalidKey", StringComparison.OrdinalIgnoreCase)
                        ? StorageKmsErrorCategory.KeyInvalid : StorageKmsErrorCategory.KeyUnavailable;
        }
        var errorCode = category.Value switch
        {
            StorageKmsErrorCategory.PermissionDenied => StorageKmsErrorCodes.PermissionDenied,
            StorageKmsErrorCategory.KeyNotFound => StorageKmsErrorCodes.KeyNotFound,
            StorageKmsErrorCategory.KeyUnavailable => StorageKmsErrorCodes.KeyUnavailable,
            _ => StorageKmsErrorCodes.KeyInvalid,
        };
        return new StorageKmsException(
            errorCode, category.Value, exception.Operation, code ?? exception.Category.ToString(), exception);
    }
}

/// <summary>SSE-KMS 上传/读取路径：注入 KMS 字段并经 Head/Get 校验元数据，失败一律 fail-closed。</summary>
public sealed class SseKmsStorageService
{
    private readonly IS3Provider _provider;
    private readonly string _keyId;

    public SseKmsStorageService(StorageProfile profile, IS3Provider provider)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(provider);
        KeyReference = StorageEncryptionKeyResolver.Resolve(profile);
        if (KeyReference.Mode != StorageEncryptionMode.SseKms)
            throw new StorageEncryptionConfigurationException(
                StorageEncryptionConfigurationException.KeyModeMismatch, "SSE-KMS 路径仅接受 SseKms 加密模式的 StorageProfile。");
        _provider = provider;
        _keyId = KeyReference.KeyId;
    }

    public StorageEncryptionKeyReference KeyReference { get; }

    public async Task<S3PutResult> PutAsync(S3PutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var encrypted = new S3PutRequest(
            request.ObjectKey, request.Content, request.ContentLength, request.ContentType,
            request.Metadata, request.Conditions, ResolveRequestKey(request.SseKmsKeyId));
        var result = await GuardAsync(() => _provider.PutAsync(encrypted, cancellationToken));
        await VerifyEncryptedAsync(request.ObjectKey, result.VersionId, "PutObject", cancellationToken);
        return result;
    }

    public async Task<S3PutResult> PutMultipartAsync(S3MultipartPutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var encrypted = new S3MultipartPutRequest(
            request.ObjectKey, request.Content, request.PartSizeBytes, request.ContentType,
            request.Metadata, request.Conditions, ResolveRequestKey(request.SseKmsKeyId));
        var result = await GuardAsync(() => _provider.PutMultipartAsync(encrypted, cancellationToken));
        await VerifyEncryptedAsync(request.ObjectKey, result.VersionId, "PutMultipartObject", cancellationToken);
        return result;
    }

    public async Task<S3ObjectInfo?> HeadAsync(
        string objectKey, string? versionId = null, CancellationToken cancellationToken = default)
    {
        var info = await GuardAsync(() => _provider.HeadAsync(objectKey, versionId, cancellationToken));
        if (info is null) return null;
        EnsureEncrypted(info, "HeadObject");
        return info;
    }

    public async Task<S3ObjectContent?> OpenAsync(
        string objectKey, string? versionId = null, CancellationToken cancellationToken = default)
    {
        var content = await GuardAsync(() => _provider.GetAsync(objectKey, versionId, cancellationToken));
        if (content is null) return null;
        try
        {
            EnsureEncrypted(content.Info, "GetObject");
            return content;
        }
        catch (StorageKmsException)
        {
            await content.DisposeAsync();
            throw;
        }
    }

    private async Task VerifyEncryptedAsync(
        string objectKey, string? versionId, string operation, CancellationToken cancellationToken)
    {
        var info = await GuardAsync(() => _provider.HeadAsync(objectKey, versionId, cancellationToken));
        if (info is null)
            throw new StorageKmsException(
                StorageKmsErrorCodes.SseNotApplied, StorageKmsErrorCategory.SseNotApplied, operation, "HeadObject");
        EnsureEncrypted(info, operation);
    }

    private void EnsureEncrypted(S3ObjectInfo info, string operation)
    {
        if (!string.Equals(info.ServerSideEncryption, "aws:kms", StringComparison.OrdinalIgnoreCase))
            throw new StorageKmsException(
                StorageKmsErrorCodes.SseNotApplied, StorageKmsErrorCategory.SseNotApplied, operation, info.ServerSideEncryption);
        if (!MatchesKeyReference(info.KmsKeyId))
            throw new StorageKmsException(
                StorageKmsErrorCodes.KeyMismatch, StorageKmsErrorCategory.KeyMismatch, operation, "KmsKeyIdMismatch");
    }

    private bool MatchesKeyReference(string? actualKeyId) =>
        actualKeyId is not null
        && (string.Equals(actualKeyId, _keyId, StringComparison.Ordinal)
            || string.Equals(actualKeyId, "arn:aws:kms:" + _keyId, StringComparison.Ordinal)
            || (_keyId.StartsWith("alias/", StringComparison.Ordinal)
                && actualKeyId.StartsWith("arn:aws:kms:", StringComparison.Ordinal)
                && actualKeyId.EndsWith(":" + _keyId, StringComparison.Ordinal)));

    private string ResolveRequestKey(string? keyId)
    {
        if (keyId is not null && !string.Equals(keyId, _keyId, StringComparison.Ordinal))
        {
            throw new StorageEncryptionConfigurationException(
                StorageEncryptionConfigurationException.KeyModeMismatch,
                "请求携带的 SSE-KMS 密钥引用与 Profile 不一致。");
        }
        return _keyId;
    }

    private static async Task<T> GuardAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (S3ProviderException exception)
        {
            var mapped = StorageKmsErrors.TryMap(exception);
            if (mapped is not null) throw mapped;
            throw;
        }
    }
}
