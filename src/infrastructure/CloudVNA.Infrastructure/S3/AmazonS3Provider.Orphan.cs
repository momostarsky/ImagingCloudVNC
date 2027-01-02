using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using CloudVNA.Modules.Storage.Application.Orphans;

namespace CloudVNA.Infrastructure.S3;

/// <summary>AmazonS3Provider 的 Orphan GC 扩展：受控前缀列举（ListObjectsV2）与幂等删除（DeleteObject）。</summary>
internal sealed partial class AmazonS3Provider : IS3OrphanObjectStore
{
    public async Task<OrphanObjectPage> ListObjectsAsync(
        string prefix,
        string? continuationToken = null,
        CancellationToken cancellationToken = default)
    {
        var fullPrefix = ResolveListingPrefix(prefix);
        var request = new ListObjectsV2Request
        {
            BucketName = BucketName,
            Prefix = fullPrefix,
            ContinuationToken = string.IsNullOrEmpty(continuationToken) ? null : continuationToken,
        };
        var response = await ExecuteAsync(
            "ListObjectsV2",
            retrySafe: true,
            (_, token) => _client.ListObjectsV2Async(request, token),
            cancellationToken);
        var objects = new List<OrphanBucketObject>();
        foreach (var item in response.S3Objects ?? [])
        {
            if (string.IsNullOrWhiteSpace(item.Key))
            {
                continue;
            }

            var modified = item.LastModified ?? DateTime.MinValue;
            var lastModified = new DateTimeOffset(
                DateTime.SpecifyKind(modified.ToUniversalTime(), DateTimeKind.Utc));
            objects.Add(new OrphanBucketObject(item.Key, item.Size ?? 0, lastModified));
        }

        var nextToken = string.IsNullOrWhiteSpace(response.NextContinuationToken)
            ? null
            : response.NextContinuationToken;
        return new OrphanObjectPage(objects, response.IsTruncated == true ? nextToken : null);
    }

    public async Task DeleteObjectAsync(
        string objectKey,
        string? versionId = null,
        CancellationToken cancellationToken = default)
    {
        var key = ResolveKey(objectKey);
        ValidateVersionId(versionId);
        await ExecuteAsync(
            "DeleteObject",
            retrySafe: true,
            async (_, token) =>
            {
                try
                {
                    await _client.DeleteObjectAsync(new DeleteObjectRequest
                    {
                        BucketName = BucketName,
                        Key = key,
                        VersionId = versionId,
                    }, token);
                }
                catch (AmazonS3Exception exception) when (IsNotFound(exception)
                    || string.Equals(exception.ErrorCode, "NoSuchVersion", StringComparison.OrdinalIgnoreCase))
                {
                }

                return true;
            },
            cancellationToken);
    }

    private string ResolveListingPrefix(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix.Contains('\\', StringComparison.Ordinal) || prefix.Any(char.IsControl))
        {
            throw new ArgumentException("列举前缀包含非法字符。", nameof(prefix));
        }

        if (prefix.StartsWith('/') || prefix.Contains("//", StringComparison.Ordinal)
            || prefix.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("列举前缀不得以斜线开头、含双斜线或路径穿越。", nameof(prefix));
        }

        if (Encoding.UTF8.GetByteCount(prefix) > MaxObjectKeyBytes)
        {
            throw new ArgumentException($"列举前缀不能超过 {MaxObjectKeyBytes} 字节。", nameof(prefix));
        }

        return prefix;
    }
}
