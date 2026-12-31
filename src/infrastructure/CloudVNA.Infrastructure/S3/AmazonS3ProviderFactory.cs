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
    public IS3Provider Create(StorageProfile profile, S3ProviderCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(credentials);
        return new AmazonS3Provider(profile, credentials);
    }
}

internal sealed class AmazonS3Provider : IS3Provider
{
    private const int MaxObjectKeyBytes = 1024;
    private readonly IAmazonS3 _client;
    private readonly string _keyPrefix;

    public AmazonS3Provider(StorageProfile profile, S3ProviderCredentials credentials)
    {
        var config = new AmazonS3Config
        {
            ServiceURL = profile.Endpoint,
            ForcePathStyle = true,
            AuthenticationRegion = profile.Region,
            UseHttp = profile.Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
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
            request = new S3PutRequest(request.ObjectKey, new MemoryStream([], writable: false), 0, request.ContentType, request.Metadata);
        }

        var sdkRequest = new PutObjectRequest
        {
            BucketName = BucketName,
            Key = key,
            InputStream = request.Content,
            ContentType = request.ContentType,
            UseChunkEncoding = true,
        };
        sdkRequest.Headers.ContentLength = request.ContentLength;
        foreach (var pair in request.Metadata)
        {
            sdkRequest.Metadata[pair.Key] = pair.Value;
        }

        var response = await _client.PutObjectAsync(sdkRequest, cancellationToken);
        return new S3PutResult(key, request.ContentLength, NormalizeETag(response.ETag), NullIfWhiteSpace(response.VersionId));
    }

    public async Task<S3ObjectContent?> GetAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var key = ResolveKey(objectKey);
        try
        {
            var response = await _client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = BucketName,
                Key = key,
            }, cancellationToken);
            var info = new S3ObjectInfo(
                key,
                response.Headers.ContentLength,
                NormalizeETag(response.ETag),
                NullIfWhiteSpace(response.Headers.ContentType),
                NullIfWhiteSpace(response.VersionId),
                CopyMetadata(response.Metadata));
            return new S3ObjectContent(info, response.ResponseStream, () =>
            {
                response.Dispose();
                return ValueTask.CompletedTask;
            });
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex))
        {
            return null;
        }
    }

    public async Task<S3ObjectInfo?> HeadAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var key = ResolveKey(objectKey);
        try
        {
            var response = await _client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = BucketName,
                Key = key,
            }, cancellationToken);
            return new S3ObjectInfo(
                key,
                response.Headers.ContentLength,
                NormalizeETag(response.ETag),
                NullIfWhiteSpace(response.Headers.ContentType),
                NullIfWhiteSpace(response.VersionId),
                CopyMetadata(response.Metadata));
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex))
        {
            return null;
        }
    }

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default) =>
        await HeadAsync(objectKey, cancellationToken) is not null;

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
        foreach (var pair in request.Metadata)
        {
            sdkRequest.Metadata[pair.Key] = pair.Value;
        }

        var response = await _client.InitiateMultipartUploadAsync(sdkRequest, cancellationToken);
        return new S3MultipartUpload(key, response.UploadId);
    }

    public async Task<S3UploadedPart> UploadPartAsync(
        S3UploadPartRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = ResolveKey(request.ObjectKey);
        var stream = request.ContentLength == 0
            ? new MemoryStream([], writable: false)
            : request.Content;
        var sdkRequest = new UploadPartRequest
        {
            BucketName = BucketName,
            Key = key,
            UploadId = request.UploadId,
            PartNumber = request.PartNumber,
            PartSize = request.ContentLength,
            InputStream = stream,
            UseChunkEncoding = true,
        };
        var response = await _client.UploadPartAsync(sdkRequest, cancellationToken);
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
        };
        var response = await _client.CompleteMultipartUploadAsync(sdkRequest, cancellationToken);
        var head = await HeadAsync(request.ObjectKey, cancellationToken)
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
        try
        {
            await _client.AbortMultipartUploadAsync(new AbortMultipartUploadRequest
            {
                BucketName = BucketName,
                Key = key,
                UploadId = uploadId,
            }, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (IsNotFound(ex) || string.Equals(ex.ErrorCode, "NoSuchUpload", StringComparison.OrdinalIgnoreCase))
        {
        }
    }

    public async Task<S3PutResult> PutMultipartAsync(
        S3MultipartPutRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = ResolveKey(request.ObjectKey);
        var upload = await InitiateMultipartUploadAsync(
            new S3MultipartInitiateRequest(request.ObjectKey, request.ContentType, request.Metadata),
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
                new S3CompleteMultipartRequest(request.ObjectKey, upload.UploadId, parts),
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

    private static bool IsNotFound(AmazonS3Exception exception) =>
        exception.StatusCode == System.Net.HttpStatusCode.NotFound
        || string.Equals(exception.ErrorCode, "NoSuchKey", StringComparison.OrdinalIgnoreCase)
        || string.Equals(exception.ErrorCode, "NotFound", StringComparison.OrdinalIgnoreCase);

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
