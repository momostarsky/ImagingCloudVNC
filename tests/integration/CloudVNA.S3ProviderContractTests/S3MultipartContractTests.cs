using System.Buffers;
using System.Net;
using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>CVNA-M1-T02-S02：Multipart 初始化/分片上传/完成/失败 Abort 契约测试（本地 MinIO 等价环境）。</summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T02-S02")]
public sealed class S3MultipartContractTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task Multipart_upload_103mib_default_part_size_roundtrips_and_leaves_no_upload()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/multipart-default/"));
        const int size = 100 * 1024 * 1024 + 3 * 1024 * 1024;
        const uint seed = 0x103u;
        const string key = "bulk/multipart-103mib-default.bin";
        var expectedHash = await HashAsync(new PatternStream(size, seed, seekable: false));

        var beforePut = GC.GetTotalAllocatedBytes(precise: true);
        S3PutResult put;
        using (var source = new PatternStream(size, seed, seekable: false))
        {
            put = await provider.PutMultipartAsync(new S3MultipartPutRequest(key, source));
        }
        var putAllocated = GC.GetTotalAllocatedBytes(precise: true) - beforePut;

        const int expectedParts = 13;
        Assert.Equal(
            expectedParts,
            (int)Math.Ceiling(size / (double)S3MultipartConstraints.DefaultPartSizeBytes));
        Assert.Equal("hospital-a/multipart-default/" + key, put.Key);
        Assert.Equal(size, put.ContentLength);
        AssertMultipartETag(put.ETag, expectedParts);

        var head = await provider.HeadAsync(key);
        Assert.NotNull(head);
        Assert.Equal(size, head.ContentLength);
        Assert.Equal(put.ETag, head.ETag);

        var actualHash = await HashObjectAsync(provider, key);
        Assert.Equal(Convert.ToHexString(expectedHash), Convert.ToHexString(actualHash));

        using var client = fixture.CreateClient();
        var uploadsRemaining = await CountActiveUploadsAsync(client, put.Key);
        Assert.Equal(0, uploadsRemaining);
        const int allocationThreshold = 64 * 1024 * 1024;
        Assert.True(putAllocated < allocationThreshold, $"PutMultipart allocated {putAllocated} bytes for {size} byte object");
        output.WriteLine(
            $"TC_STO_008_DEFAULT=PASS size_bytes={size} part_size_bytes={S3MultipartConstraints.DefaultPartSizeBytes} " +
            $"parts={expectedParts} etag_suffix=-{expectedParts} sha256_match=true put_allocated_bytes={putAllocated} " +
            $"threshold_bytes={allocationThreshold} uploads_remaining={uploadsRemaining} source_seekable=false");
    }

    [Fact]
    public async Task Multipart_upload_103mib_min_part_size_5mib_roundtrips_and_leaves_no_upload()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/multipart-min/"));
        const int size = 100 * 1024 * 1024 + 3 * 1024 * 1024;
        const uint seed = 0x5A02u;
        const string key = "bulk/multipart-103mib-min-part.bin";
        var expectedHash = await HashAsync(new PatternStream(size, seed, seekable: false));

        S3PutResult put;
        using (var source = new PatternStream(size, seed, seekable: false))
        {
            put = await provider.PutMultipartAsync(
                new S3MultipartPutRequest(key, source, S3MultipartConstraints.MinPartSizeBytes));
        }

        const int expectedParts = 21;
        Assert.Equal(
            expectedParts,
            (int)Math.Ceiling(size / (double)S3MultipartConstraints.MinPartSizeBytes));
        Assert.Equal("hospital-a/multipart-min/" + key, put.Key);
        Assert.Equal(size, put.ContentLength);
        AssertMultipartETag(put.ETag, expectedParts);

        var head = await provider.HeadAsync(key);
        Assert.NotNull(head);
        Assert.Equal(size, head.ContentLength);
        Assert.Equal(put.ETag, head.ETag);

        var actualHash = await HashObjectAsync(provider, key);
        Assert.Equal(Convert.ToHexString(expectedHash), Convert.ToHexString(actualHash));

        using var client = fixture.CreateClient();
        var uploadsRemaining = await CountActiveUploadsAsync(client, put.Key);
        Assert.Equal(0, uploadsRemaining);
        output.WriteLine(
            $"TC_STO_008_MIN_PART=PASS size_bytes={size} part_size_bytes={S3MultipartConstraints.MinPartSizeBytes} " +
            $"parts={expectedParts} tail_bytes={size - (expectedParts - 1) * S3MultipartConstraints.MinPartSizeBytes} " +
            $"etag_suffix=-{expectedParts} sha256_match=true uploads_remaining={uploadsRemaining} source_seekable=false");
    }

    [Fact]
    public async Task Multipart_abort_after_three_parts_cleans_up_parts_and_leaves_no_object()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/multipart-abort/"));
        const int partSize = 35 * 1024 * 1024;
        const string key = "bulk/multipart-aborted-105mib.bin";
        const string fullKey = "hospital-a/multipart-abort/" + key;
        var upload = await provider.InitiateMultipartUploadAsync(
            new S3MultipartInitiateRequest(
                key,
                "application/octet-stream",
                new Dictionary<string, string> { ["stage"] = "abort-test" }));
        Assert.Equal(fullKey, upload.Key);
        Assert.False(string.IsNullOrWhiteSpace(upload.UploadId));

        for (var partNumber = 1; partNumber <= 3; partNumber++)
        {
            using var source = new PatternStream(partSize, (uint)(0xAB00 + partNumber), seekable: true);
            var part = await provider.UploadPartAsync(
                new S3UploadPartRequest(key, upload.UploadId, partNumber, source, partSize));
            Assert.Equal(partNumber, part.PartNumber);
            Assert.False(string.IsNullOrWhiteSpace(part.ETag));
            Assert.DoesNotContain("\"", part.ETag, StringComparison.Ordinal);
        }

        using var client = fixture.CreateClient();
        var partsBeforeAbort = await CountPartsAsync(client, fullKey, upload.UploadId);
        var uploadsBeforeAbort = await CountActiveUploadsAsync(client, fullKey);
        Assert.Equal(3, partsBeforeAbort);
        Assert.Equal(1, uploadsBeforeAbort);

        await provider.AbortMultipartUploadAsync(key, upload.UploadId);
        await provider.AbortMultipartUploadAsync(key, upload.UploadId);

        var uploadsAfterAbort = await CountActiveUploadsAsync(client, fullKey);
        var partsAfterAbort = await CountPartsAsync(client, fullKey, upload.UploadId);
        Assert.Equal(0, uploadsAfterAbort);
        Assert.Equal(0, partsAfterAbort);
        Assert.Null(await provider.HeadAsync(key));
        Assert.Null(await provider.GetAsync(key));
        output.WriteLine(
            $"TC_STO_009_ABORT=PASS uploaded_parts=3 uploaded_bytes={3 * partSize} list_parts_before_abort={partsBeforeAbort} " +
            $"uploads_after_abort={uploadsAfterAbort} parts_after_abort={partsAfterAbort} object_visible_after_abort=false");
    }

    [Fact]
    public async Task Multipart_source_stream_failure_mid_upload_aborts_and_cleans_up()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/multipart-failure/"));
        const int partSize = S3MultipartConstraints.MinPartSizeBytes;
        const int bytesBeforeFailure = partSize + 64 * 1024;
        const string key = "bulk/multipart-io-failure.bin";
        const string fullKey = "hospital-a/multipart-failure/" + key;
        var source = new FailingAfterBytesStream(bytesBeforeFailure, 0xFA11u);
        var request = new S3MultipartPutRequest(key, source, partSize);

        var exception = await Assert.ThrowsAsync<IOException>(() => provider.PutMultipartAsync(request));
        Assert.Contains("simulated network failure", exception.Message, StringComparison.Ordinal);

        using var client = fixture.CreateClient();
        var uploadsRemaining = await CountActiveUploadsAsync(client, fullKey);
        Assert.Equal(0, uploadsRemaining);
        Assert.Null(await provider.HeadAsync(key));
        Assert.Null(await provider.GetAsync(key));
        output.WriteLine(
            $"TC_STO_009_STREAM_FAILURE=PASS part_size_bytes={partSize} bytes_before_failure={bytesBeforeFailure} " +
            $"exception=IOException uploads_remaining={uploadsRemaining} object_visible=false");
    }

    [Fact]
    public async Task Multipart_invalid_arguments_and_keys_are_rejected()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/multipart-validation/"));
        string[] invalidKeys = ["/absolute", "trailing/", "../escape", "a//b"];
        foreach (var key in invalidKeys)
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                provider.InitiateMultipartUploadAsync(new S3MultipartInitiateRequest(key)));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                provider.UploadPartAsync(new S3UploadPartRequest(key, "upload-id", 1, Stream.Null, 1)));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                provider.CompleteMultipartUploadAsync(
                    new S3CompleteMultipartRequest(key, "upload-id", [new S3UploadedPart(1, "etag")])));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.AbortMultipartUploadAsync(key, "upload-id"));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                provider.PutMultipartAsync(new S3MultipartPutRequest(key, Stream.Null)));
        }

        Assert.Throws<ArgumentException>(() => new S3MultipartInitiateRequest(""));
        Assert.Throws<ArgumentException>(() => new S3MultipartInitiateRequest("valid.bin", " "));
        Assert.Throws<ArgumentException>(() => new S3UploadPartRequest("valid.bin", " ", 1, Stream.Null, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3UploadPartRequest("valid.bin", "upload", 0, Stream.Null, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3UploadPartRequest("valid.bin", "upload", 10001, Stream.Null, 1));
        Assert.Throws<ArgumentNullException>(() => new S3UploadPartRequest("valid.bin", "upload", 1, null!, 1));
        Assert.Throws<ArgumentException>(() =>
            new S3UploadPartRequest("valid.bin", "upload", 1, new PatternStream(1, 1, seekable: false), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3UploadPartRequest("valid.bin", "upload", 1, Stream.Null, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new S3MultipartPutRequest("valid.bin", Stream.Null, S3MultipartConstraints.MinPartSizeBytes - 1));
        Assert.Throws<ArgumentException>(() => new S3MultipartPutRequest("", Stream.Null));
        Assert.Throws<ArgumentNullException>(() => new S3MultipartPutRequest("valid.bin", null!));
        Assert.Throws<ArgumentException>(() => new S3MultipartPutRequest("valid.bin", Stream.Null, S3MultipartConstraints.MinPartSizeBytes, " "));
        Assert.Throws<ArgumentNullException>(() => new S3CompleteMultipartRequest("valid.bin", "upload", null!));
        Assert.Throws<ArgumentException>(() => new S3CompleteMultipartRequest("valid.bin", "upload", []));
        Assert.Throws<ArgumentException>(() => new S3CompleteMultipartRequest("valid.bin", " ", [new S3UploadedPart(1, "etag")]));
        Assert.Throws<ArgumentException>(() =>
            new S3CompleteMultipartRequest("valid.bin", "upload", [new S3UploadedPart(2, "a"), new S3UploadedPart(1, "b")]));
        Assert.Throws<ArgumentException>(() =>
            new S3CompleteMultipartRequest("valid.bin", "upload", [new S3UploadedPart(1, "a"), new S3UploadedPart(1, "b")]));
        Assert.Throws<ArgumentException>(() =>
            new S3CompleteMultipartRequest("valid.bin", "upload", new S3UploadedPart[] { null! }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3UploadedPart(0, "etag"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3UploadedPart(10001, "etag"));
        Assert.Throws<ArgumentException>(() => new S3UploadedPart(1, " "));
        Assert.Throws<ArgumentException>(() => new S3MultipartUpload("", "upload"));
        Assert.Throws<ArgumentException>(() => new S3MultipartUpload("key", " "));
        await Assert.ThrowsAsync<ArgumentNullException>(() => provider.InitiateMultipartUploadAsync(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => provider.UploadPartAsync(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => provider.CompleteMultipartUploadAsync(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(() => provider.PutMultipartAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => provider.AbortMultipartUploadAsync("valid.bin", " "));
        output.WriteLine("S3_MULTIPART_VALIDATION=PASS invalid_key_cases=20 argument_cases=28");
    }

    private IS3Provider CreateProvider(StorageProfile profile) =>
        _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));

    private StorageProfile CreateProfile(string keyPrefix, string name = "multipart-contract-profile") =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            name,
            StorageProviderType.S3,
            fixture.Endpoint,
            fixture.Region,
            fixture.Bucket,
            keyPrefix,
            "env://CLOUDVNA_S3_TEST_SECRET_REF",
            StorageEncryptionMode.EnvelopeAesGcm,
            "local-kek://contract-test",
            true,
            true,
            true,
            StorageLifecycleClass.Standard);

    private async Task<int> CountActiveUploadsAsync(AmazonS3Client client, string fullKey)
    {
        var response = await client.ListMultipartUploadsAsync(new ListMultipartUploadsRequest
        {
            BucketName = fixture.Bucket,
            Prefix = fullKey,
        });
        return response.MultipartUploads?.Count(
            upload => string.Equals(upload.Key, fullKey, StringComparison.Ordinal)) ?? 0;
    }

    private async Task<int> CountPartsAsync(AmazonS3Client client, string fullKey, string uploadId)
    {
        try
        {
            var response = await client.ListPartsAsync(new ListPartsRequest
            {
                BucketName = fixture.Bucket,
                Key = fullKey,
                UploadId = uploadId,
            });
            return response.Parts?.Count ?? 0;
        }
        catch (AmazonS3Exception ex) when (
            ex.StatusCode == HttpStatusCode.NotFound
            || string.Equals(ex.ErrorCode, "NoSuchUpload", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }
    }

    private static void AssertMultipartETag(string? etag, int expectedParts)
    {
        Assert.False(string.IsNullOrWhiteSpace(etag));
        Assert.DoesNotContain("\"", etag!, StringComparison.Ordinal);
        Assert.Matches($"^[0-9a-fA-F]{{32}}-{expectedParts}$", etag!);
    }

    private static async Task<byte[]> HashObjectAsync(IS3Provider provider, string key)
    {
        var result = await provider.GetAsync(key);
        Assert.NotNull(result);
        await using (result!)
        {
            return await HashAsync(result.Content);
        }
    }

    private static async Task<byte[]> HashAsync(Stream stream)
    {
        await using (stream)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
            try
            {
                int read;
                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                }
                return hash.GetHashAndReset();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }
}

/// <summary>在累计输出指定字节后抛出 IOException 的不可寻址流，用于模拟网络断流。</summary>
internal sealed class FailingAfterBytesStream : Stream
{
    private readonly long _failAfterBytes;
    private readonly uint _seed;
    private long _position;

    public FailingAfterBytesStream(long failAfterBytes, uint seed)
    {
        _failAfterBytes = failAfterBytes;
        _seed = seed;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException("故障注入流禁止访问 Length。");

    public override long Position
    {
        get => throw new NotSupportedException("故障注入流禁止访问 Position。");
        set => throw new NotSupportedException("故障注入流禁止访问 Position。");
    }

    public override int Read(byte[] buffer, int offset, int count) => Fill(buffer.AsSpan(offset, count));

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Fill(buffer.Span));
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("故障注入流禁止 Seek。");

    public override void SetLength(long value) => throw new NotSupportedException("故障注入流禁止 SetLength。");

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("故障注入流禁止 Write。");

    private int Fill(Span<byte> destination)
    {
        if (_position >= _failAfterBytes)
        {
            throw new IOException("simulated network failure during multipart part upload");
        }

        var allowed = (int)Math.Min(destination.Length, _failAfterBytes - _position);
        for (var i = 0; i < allowed; i++)
        {
            var position = _position + i;
            destination[i] = (byte)(((position * 31) + _seed) & 0xFF);
        }

        _position += allowed;
        return allowed;
    }
}
