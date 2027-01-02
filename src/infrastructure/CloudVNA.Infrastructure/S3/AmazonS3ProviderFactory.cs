using System.Buffers;
using System.Text;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Infrastructure.S3;

/// <summary>按 StorageProfile 创建独立 AmazonS3Client 的工厂；不缓存客户端或凭据。</summary>
public sealed class AmazonS3ProviderFactory : IS3ProviderFactory
{
    public IS3Provider Create(
        StorageProfile profile,
        S3ProviderCredentials credentials,
        S3ProviderOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(credentials);
        return new AmazonS3Provider(profile, credentials, options ?? S3ProviderOptions.Default);
    }
}

internal sealed partial class AmazonS3Provider : IS3Provider
{
    private const int MaxObjectKeyBytes = 1024;
    private readonly IAmazonS3 _client;
    private readonly string _keyPrefix;
    private readonly S3ProviderOptions _options;

    public AmazonS3Provider(StorageProfile profile, S3ProviderCredentials credentials, S3ProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        var config = new AmazonS3Config
        {
            ServiceURL = profile.Endpoint,
            ForcePathStyle = true,
            AuthenticationRegion = profile.Region,
            UseHttp = profile.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
            MaxErrorRetry = 0,
            Timeout = options.OperationTimeout + TimeSpan.FromSeconds(1),
        };
        AWSCredentials awsCredentials = credentials.SessionToken is null
            ? new BasicAWSCredentials(credentials.AccessKey, credentials.SecretKey)
            : new SessionAWSCredentials(credentials.AccessKey, credentials.SecretKey, credentials.SessionToken);
        _client = new AmazonS3Client(awsCredentials, config);
        BucketName = profile.BucketName;
        _keyPrefix = profile.KeyPrefix;
    }

    public string BucketName { get; }

    public async Task<S3PutResult> PutAsync(S3PutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = ResolveKey(request.ObjectKey);
        if (request.ContentLength == 0)
        {
            request = new S3PutRequest(
                request.ObjectKey,
                new MemoryStream([], writable: false),
                0,
                request.ContentType,
                request.Metadata,
                request.Conditions,
                request.SseKmsKeyId);
        }

        var sdkRequest = new PutObjectRequest
        {
            BucketName = BucketName,
            Key = key,
            InputStream = request.Content,
            ContentType = request.ContentType,
            UseChunkEncoding = true,
            IfMatch = FormatCondition(request.Conditions?.IfMatch),
            IfNoneMatch = FormatCondition(request.Conditions?.IfNoneMatch),
        };
        if (request.SseKmsKeyId is not null)
        {
            sdkRequest.ServerSideEncryptionMethod = ServerSideEncryptionMethod.AWSKMS;
            sdkRequest.ServerSideEncryptionKeyManagementServiceKeyId = request.SseKmsKeyId;
        }
        sdkRequest.Headers.ContentLength = request.ContentLength;
        foreach (var pair in request.Metadata)
        {
            sdkRequest.Metadata[pair.Key] = pair.Value;
        }

        var response = await ExecuteAsync(
            "PutObject",
            retrySafe: false,
            (_, token) => _client.PutObjectAsync(sdkRequest, token),
            cancellationToken);
        return new S3PutResult(key, request.ContentLength, NormalizeETag(response.ETag), NullIfWhiteSpace(response.VersionId));
    }

    public async Task<S3ObjectContent?> GetAsync(
        string objectKey,
        string? versionId = null,
        CancellationToken cancellationToken = default)
    {
        var key = ResolveKey(objectKey);
        ValidateVersionId(versionId);
        var response = await ExecuteAsync(
            "GetObject",
            retrySafe: true,
            async (_, token) =>
            {
                try
                {
                    return await _client.GetObjectAsync(new GetObjectRequest
                    {
                        BucketName = BucketName,
                        Key = key,
                        VersionId = versionId,
                    }, token);
                }
                catch (AmazonS3Exception ex) when (IsNotFound(ex) || IsVersionUnavailable(ex))
                {
                    return null;
                }
            },
            cancellationToken);
        if (response is null)
        {
            return null;
        }

        var info = new S3ObjectInfo(
            key,
            response.Headers.ContentLength,
            NormalizeETag(response.ETag),
            NullIfWhiteSpace(response.Headers.ContentType),
            NullIfWhiteSpace(response.VersionId),
            CopyMetadata(response.Metadata),
            NullIfWhiteSpace(response.ServerSideEncryptionMethod?.Value),
            NullIfWhiteSpace(response.ServerSideEncryptionKeyManagementServiceKeyId));
        return new S3ObjectContent(info, response.ResponseStream, () =>
        {
            response.Dispose();
            return ValueTask.CompletedTask;
        });
    }

    public async Task<S3ObjectInfo?> HeadAsync(
        string objectKey,
        string? versionId = null,
        CancellationToken cancellationToken = default)
    {
        var key = ResolveKey(objectKey);
        ValidateVersionId(versionId);
        var response = await ExecuteAsync(
            "HeadObject",
            retrySafe: true,
            async (_, token) =>
            {
                try
                {
                    return await _client.GetObjectMetadataAsync(new GetObjectMetadataRequest
                    {
                        BucketName = BucketName,
                        Key = key,
                        VersionId = versionId,
                    }, token);
                }
                catch (AmazonS3Exception ex) when (IsNotFound(ex) || IsVersionUnavailable(ex))
                {
                    return null;
                }
            },
            cancellationToken);
        if (response is null)
        {
            return null;
        }

        return new S3ObjectInfo(
            key,
            response.Headers.ContentLength,
            NormalizeETag(response.ETag),
            NullIfWhiteSpace(response.Headers.ContentType),
            NullIfWhiteSpace(response.VersionId),
            CopyMetadata(response.Metadata),
            NullIfWhiteSpace(response.ServerSideEncryptionMethod?.Value),
            NullIfWhiteSpace(response.ServerSideEncryptionKeyManagementServiceKeyId));
    }

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default) =>
        await HeadAsync(objectKey, cancellationToken: cancellationToken) is not null;

    public async Task<S3MultipartUpload> InitiateMultipartUploadAsync(
        S3MultipartInitiateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = ResolveKey(request.ObjectKey);
        var sdkRequest = new InitiateMultipartUploadRequest
        {
            BucketName = BucketName,
            Key = key,
            ContentType = request.ContentType,
        };
        if (request.SseKmsKeyId is not null)
        {
            sdkRequest.ServerSideEncryptionMethod = ServerSideEncryptionMethod.AWSKMS;
            sdkRequest.ServerSideEncryptionKeyManagementServiceKeyId = request.SseKmsKeyId;
        }

        foreach (var pair in request.Metadata)
        {
            sdkRequest.Metadata[pair.Key] = pair.Value;
        }

        var response = await ExecuteAsync(
            "InitiateMultipartUpload",
            retrySafe: false,
            (_, token) => _client.InitiateMultipartUploadAsync(sdkRequest, token),
            cancellationToken);
        return new S3MultipartUpload(key, response.UploadId);
    }

    public async Task<S3UploadedPart> UploadPartAsync(
        S3UploadPartRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = ResolveKey(request.ObjectKey);
        var emptyPart = request.ContentLength == 0;
        var initialPosition = emptyPart ? 0 : request.Content.Position;
        var response = await ExecuteAsync(
            "UploadPart",
            retrySafe: true,
            (attempt, token) =>
            {
                if (!emptyPart && attempt > 1)
                {
                    request.Content.Position = initialPosition;
                }

                var stream = emptyPart
                    ? new MemoryStream([], writable: false)
                    : request.Content;
                return _client.UploadPartAsync(new UploadPartRequest
                {
                    BucketName = BucketName,
                    Key = key,
                    UploadId = request.UploadId,
                    PartNumber = request.PartNumber,
                    PartSize = request.ContentLength,
                    InputStream = stream,
                    UseChunkEncoding = true,
                }, token);
            },
            cancellationToken);
        var etag = NormalizeETag(response.ETag)
            ?? throw new InvalidOperationException("UploadPart 响应缺少 ETag。");
        return new S3UploadedPart(request.PartNumber, etag);
    }

    public async Task<S3PutResult> CompleteMultipartUploadAsync(
        S3CompleteMultipartRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = ResolveKey(request.ObjectKey);
        var sdkRequest = new CompleteMultipartUploadRequest
        {
            BucketName = BucketName,
            Key = key,
            UploadId = request.UploadId,
            PartETags = request.Parts
                .Select(part => new PartETag(part.PartNumber, QuoteETag(part.ETag)))
                .ToList(),
            IfMatch = FormatCondition(request.Conditions?.IfMatch),
            IfNoneMatch = FormatCondition(request.Conditions?.IfNoneMatch),
        };
        var response = await ExecuteAsync(
            "CompleteMultipartUpload",
            retrySafe: false,
            (_, token) => _client.CompleteMultipartUploadAsync(sdkRequest, token),
            cancellationToken);
        var head = await HeadAsync(request.ObjectKey, cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("Multipart 完成后的对象不存在。");
        return new S3PutResult(
            key,
            head.ContentLength,
            NormalizeETag(response.ETag) ?? head.ETag,
            NullIfWhiteSpace(response.VersionId) ?? head.VersionId);
    }

    public async Task AbortMultipartUploadAsync(
        string objectKey,
        string uploadId,
        CancellationToken cancellationToken = default)
    {
        var key = ResolveKey(objectKey);
        if (string.IsNullOrWhiteSpace(uploadId)) throw new ArgumentException("UploadId 不能为空。", nameof(uploadId));
        await ExecuteAsync(
            "AbortMultipartUpload",
            retrySafe: true,
            async (_, token) =>
            {
                try
                {
                    await _client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest
                    {
                        BucketName = BucketName,
                        Key = key,
                        UploadId = uploadId,
                    }, token);
                }
                catch (AmazonS3Exception ex) when (IsNotFound(ex) || string.Equals(ex.ErrorCode, "NoSuchUpload", StringComparison.OrdinalIgnoreCase))
                {
                }

                return true;
            },
            cancellationToken);
    }

    public async Task<S3PutResult> PutMultipartAsync(
        S3MultipartPutRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = ResolveKey(request.ObjectKey);
        var upload = await InitiateMultipartUploadAsync(
            new S3MultipartInitiateRequest(request.ObjectKey, request.ContentType, request.Metadata, request.SseKmsKeyId),
            cancellationToken);
        var buffer = ArrayPool<byte>.Shared.Rent(request.PartSizeBytes);
        var parts = new List<S3UploadedPart>();
        long totalBytes = 0;
        var completed = false;
        try
        {
            while (true)
            {
                if (parts.Count >= S3MultipartConstraints.MaxPartNumber)
                {
                    throw new InvalidOperationException($"分片数量超过上限 {S3MultipartConstraints.MaxPartNumber}。");
                }

                var partLength = await ReadPartAsync(request.Content, buffer.AsMemory(0, request.PartSizeBytes), cancellationToken);
                if (partLength == 0)
                {
                    break;
                }

                var partNumber = parts.Count + 1;
                await using var partStream = new MemoryStream(buffer, 0, partLength, writable: false);
                var part = await UploadPartAsync(
                    new S3UploadPartRequest(request.ObjectKey, upload.UploadId, partNumber, partStream, partLength),
                    cancellationToken);
                parts.Add(part);
                totalBytes += partLength;
            }

            if (parts.Count == 0)
            {
                throw new InvalidOperationException("Multipart 上传源流为空；零字节对象请使用 PutAsync。");
            }

            var result = await CompleteMultipartUploadAsync(
                new S3CompleteMultipartRequest(request.ObjectKey, upload.UploadId, parts, request.Conditions),
                cancellationToken);
            completed = true;
            return result with { ContentLength = totalBytes };
        }
        catch (Exception original)
        {
            if (!completed)
            {
                try
                {
                    await AbortMultipartUploadAsync(request.ObjectKey, upload.UploadId, CancellationToken.None);
                }
                catch (Exception abortException)
                {
                    throw new AggregateException("Multipart 上传失败且 Abort 清理失败。", original, abortException);
                }
            }

            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<T> ExecuteAsync<T>(
        string operation,
        bool retrySafe,
        Func<int, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var maxAttempts = retrySafe ? _options.MaxRetries + 1 : 1;
        for (var attempt = 1; ; attempt++)
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_options.OperationTimeout);
            try
            {
                return await action(attempt, timeoutCts.Token);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception exception) when (timeoutCts.IsCancellationRequested)
            {
                var timeoutException = new S3ProviderException(
                    operation,
                    S3ErrorCategory.Timeout,
                    isRetryable: true,
                    attempt,
                    innerException: exception);
                if (!retrySafe || attempt >= maxAttempts)
                {
                    throw timeoutException;
                }

                var timeoutDelay = GetRetryDelay(attempt);
                if (timeoutDelay > TimeSpan.Zero)
                {
                    await Task.Delay(timeoutDelay, cancellationToken);
                }
            }
            catch (Exception exception) when (S3ErrorMapper.TryMap(operation, exception, attempt, out var mapped))
            {
                if (!retrySafe || !mapped.IsRetryable || attempt >= maxAttempts)
                {
                    throw mapped;
                }

                var delay = GetRetryDelay(attempt);
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, cancellationToken);
                }
            }
        }
    }

    private TimeSpan GetRetryDelay(int failedAttempt)
    {
        var baseMilliseconds = _options.RetryBaseDelay.TotalMilliseconds;
        if (baseMilliseconds <= 0)
        {
            return TimeSpan.Zero;
        }

        var delay = Math.Min(baseMilliseconds * Math.Pow(2, failedAttempt - 1), 30_000);
        return TimeSpan.FromMilliseconds(delay);
    }

    private string ResolveKey(string objectKey)
    {
        if (string.IsNullOrWhiteSpace(objectKey))
        {
            throw new ArgumentException("ObjectKey 不能为空。", nameof(objectKey));
        }

        if (objectKey[0] == '/' || objectKey[^1] == '/')
        {
            throw new ArgumentException("ObjectKey 不能以斜线开头或结尾。", nameof(objectKey));
        }

        if (objectKey.Contains('\\', StringComparison.Ordinal) || objectKey.Any(char.IsControl))
        {
            throw new ArgumentException("ObjectKey 包含非法字符。", nameof(objectKey));
        }

        var segments = objectKey.Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or ".."))
        {
            throw new ArgumentException("ObjectKey 不能包含空路径段、'.' 或 '..'。", nameof(objectKey));
        }

        var fullKey = _keyPrefix + objectKey;
        if (Encoding.UTF8.GetByteCount(fullKey) > MaxObjectKeyBytes)
        {
            throw new ArgumentException($"完整 ObjectKey 不能超过 {MaxObjectKeyBytes} 字节。", nameof(objectKey));
        }

        return fullKey;
    }

    private static async Task<int> ReadPartAsync(Stream source, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var filled = 0;
        while (filled < buffer.Length)
        {
            var read = await source.ReadAsync(buffer[filled..], cancellationToken);
            if (read == 0)
            {
                break;
            }

            filled += read;
        }

        return filled;
    }

    private static string QuoteETag(string etag) =>
        etag.Length >= 2 && etag[0] == '"' && etag[^1] == '"' ? etag : $"\"{etag}\"";

    private static string? FormatCondition(string? value) =>
        value is null || string.Equals(value, S3WriteConditions.AnyETag, StringComparison.Ordinal)
            ? value
            : QuoteETag(value);

    private static void ValidateVersionId(string? versionId)
    {
        if (versionId is null)
        {
            return;
        }

        if (versionId.Length == 0 || versionId.Length > 1024 || versionId.Any(c => c < 0x21 || c > 0x7E))
        {
            throw new ArgumentException("VersionId 必须为 1–1024 个可见 ASCII 字符。", nameof(versionId));
        }
    }

    private static bool IsNotFound(AmazonS3Exception exception) =>
        exception.StatusCode == System.Net.HttpStatusCode.NotFound
        || string.Equals(exception.ErrorCode, "NoSuchKey", StringComparison.OrdinalIgnoreCase)
        || string.Equals(exception.ErrorCode, "NotFound", StringComparison.OrdinalIgnoreCase);

    private static bool IsVersionUnavailable(AmazonS3Exception exception) =>
        exception.StatusCode == System.Net.HttpStatusCode.MethodNotAllowed
        || string.Equals(exception.ErrorCode, "MethodNotAllowed", StringComparison.OrdinalIgnoreCase)
        || string.Equals(exception.ErrorCode, "NoSuchVersion", StringComparison.OrdinalIgnoreCase);

    private static string? NormalizeETag(string? etag) =>
        string.IsNullOrWhiteSpace(etag) ? null : etag.Trim().Trim('"');

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private static IReadOnlyDictionary<string, string> CopyMetadata(MetadataCollection metadata)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawKey in metadata.Keys)
        {
            var key = rawKey.StartsWith("x-amz-meta-", StringComparison.OrdinalIgnoreCase)
                ? rawKey["x-amz-meta-".Length..]
                : rawKey;
            result[key] = metadata[rawKey];
        }

        return result;
    }
}
