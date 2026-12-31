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
