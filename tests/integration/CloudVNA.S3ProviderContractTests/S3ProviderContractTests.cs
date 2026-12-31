using System.Buffers;
using System.Security.Cryptography;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

public sealed class S3ContractFixture : IAsyncLifetime
{
    public string Endpoint { get; private set; } = string.Empty;
    public string Region { get; private set; } = "us-east-1";
    public string Bucket { get; private set; } = string.Empty;
    public string AccessKey { get; private set; } = string.Empty;
    public string SecretKey { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        Endpoint = RequireEnvironment("CLOUDVNA_S3_TEST_ENDPOINT");
        Bucket = RequireEnvironment("CLOUDVNA_S3_TEST_BUCKET");
        AccessKey = RequireEnvironment("CLOUDVNA_S3_TEST_ACCESS_KEY");
        SecretKey = RequireEnvironment("CLOUDVNA_S3_TEST_SECRET_KEY");
        Region = Environment.GetEnvironmentVariable("CLOUDVNA_S3_TEST_REGION") is { Length: > 0 } region
            ? region
            : "us-east-1";

        var config = new AmazonS3Config
        {
            ServiceURL = Endpoint,
            ForcePathStyle = true,
            AuthenticationRegion = Region,
            UseHttp = Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
        };
        using var client = new AmazonS3Client(new BasicAWSCredentials(AccessKey, SecretKey), config);
        try
        {
            await client.HeadBucketAsync(new HeadBucketRequest { BucketName = Bucket });
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            await client.PutBucketAsync(new PutBucketRequest { BucketName = Bucket });
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public AmazonS3Client CreateClient() => new(new BasicAWSCredentials(AccessKey, SecretKey), new AmazonS3Config
    {
        ServiceURL = Endpoint,
        ForcePathStyle = true,
        AuthenticationRegion = Region,
        UseHttp = Endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase),
    });

    private static string RequireEnvironment(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"缺少契约测试环境变量 {name}；请通过 scripts/storage/run-s3-provider-contract-tests.sh 运行。");
}

[CollectionDefinition(Name)]
public sealed class S3ContractTestCollection : ICollectionFixture<S3ContractFixture>
{
    public const string Name = "s3-provider-contract-tests";
}

/// <summary>CVNA-M1-T02-S01：IS3Provider 流式 Put/Get/Head/Exists 最小闭环契约测试（本地 MinIO 等价环境）。</summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T02-S01")]
public sealed class S3ProviderContractTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task Put_Get_Head_Exists_roundtrip_preserves_bytes_metadata_and_etag()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/prod/"));
        const int size = 2 * 1024 * 1024;
        const uint seed = 0xA11CEu;
        var request = new S3PutRequest(
            "studies/2026/series/instance-001.dcm",
            new PatternStream(size, seed, seekable: false),
            size,
            "application/octet-stream",
            new Dictionary<string, string>
            {
                ["source"] = "contract-test",
                ["tenant-hint"] = "hospital-a",
            });

        var put = await provider.PutAsync(request);
        Assert.Equal("hospital-a/prod/studies/2026/series/instance-001.dcm", put.Key);
        Assert.Equal(size, put.ContentLength);
        Assert.False(string.IsNullOrWhiteSpace(put.ETag));
        Assert.DoesNotContain("\"", put.ETag, StringComparison.Ordinal);

        var head = await provider.HeadAsync("studies/2026/series/instance-001.dcm");
        Assert.NotNull(head);
        Assert.Equal(put.Key, head.Key);
        Assert.Equal(size, head.ContentLength);
        Assert.Equal(put.ETag, head.ETag);
        Assert.Equal("application/octet-stream", head.ContentType);
        output.WriteLine("HEAD_METADATA_KEYS=" + string.Join(",", head.Metadata.Keys));
        output.WriteLine("HEAD_METADATA_KEYS=" + string.Join(",", head.Metadata.Keys));
        Assert.Equal("contract-test", head.Metadata["source"]);
        Assert.Equal("hospital-a", head.Metadata["tenant-hint"]);
        Assert.True(await provider.ExistsAsync("studies/2026/series/instance-001.dcm"));

        var result = await provider.GetAsync("studies/2026/series/instance-001.dcm");
        Assert.NotNull(result);
        await using (result!)
        {
            Assert.Equal(size, result.Info.ContentLength);
            Assert.Equal(put.ETag, result.Info.ETag);
            Assert.Equal("contract-test", result.Info.Metadata["source"]);
            var actualHash = await HashAsync(result.Content);
            var expectedHash = await HashAsync(new PatternStream(size, seed, seekable: false));
            Assert.Equal(Convert.ToHexString(expectedHash), Convert.ToHexString(actualHash));
        }

        var emptyPut = await provider.PutAsync(new S3PutRequest("empty/zero.bin", new MemoryStream([], writable: false), 0));
        var emptyHead = await provider.HeadAsync("empty/zero.bin");
        Assert.NotNull(emptyHead);
        Assert.Equal(0, emptyHead.ContentLength);
        Assert.Equal(emptyPut.ETag, emptyHead.ETag);
        var empty = await provider.GetAsync("empty/zero.bin");
        Assert.NotNull(empty);
        await using (empty!)
        {
            Assert.Equal(0, await ReadAllBytesAsync(empty.Content));
        }
        output.WriteLine($"S3_ROUNDTRIP=PASS size_bytes={size} empty_object=true etag_present={emptyPut.ETag is not null}");
    }

    [Fact]
    public async Task Missing_object_returns_null_or_false()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/missing/"));
        await provider.PutAsync(new S3PutRequest("other/keep.bin", new MemoryStream([1, 2, 3], writable: false), 3));

        Assert.Null(await provider.HeadAsync("not-found/object.bin"));
        Assert.False(await provider.ExistsAsync("not-found/object.bin"));
        Assert.Null(await provider.GetAsync("not-found/object.bin"));
    }

    [Fact]
    public async Task Large_object_put_and_get_stream_without_full_buffering()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/large/"));
        const int size = 64 * 1024 * 1024;
        const uint seed = 0x5A17u;
        const string key = "bulk/large-64mib.bin";
        var expectedHash = await HashAsync(new PatternStream(size, seed, seekable: false));

        var beforePut = GC.GetTotalAllocatedBytes(precise: true);
        using (var source = new PatternStream(size, seed, seekable: false))
        {
            var put = await provider.PutAsync(new S3PutRequest(key, source, size, "application/octet-stream"));
            Assert.Equal(size, put.ContentLength);
        }
        var putAllocated = GC.GetTotalAllocatedBytes(precise: true) - beforePut;

        var beforeGet = GC.GetTotalAllocatedBytes(precise: true);
        byte[] actualHash;
        var result = await provider.GetAsync(key);
        Assert.NotNull(result);
        await using (result!)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
            try
            {
                long total = 0;
                int read;
                while ((read = await result.Content.ReadAsync(buffer, CancellationToken.None)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    total += read;
                }
                Assert.Equal(size, total);
                actualHash = hash.GetHashAndReset();
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        var getAllocated = GC.GetTotalAllocatedBytes(precise: true) - beforeGet;
        Assert.Equal(Convert.ToHexString(expectedHash), Convert.ToHexString(actualHash));

        const int allocationThreshold = 32 * 1024 * 1024;
        Assert.True(putAllocated < allocationThreshold, $"Put allocated {putAllocated} bytes for {size} byte object");
        Assert.True(getAllocated < allocationThreshold, $"Get allocated {getAllocated} bytes for {size} byte object");
        output.WriteLine(
            $"S3_STREAMING=PASS object_size_bytes={size} put_allocated_bytes={putAllocated} " +
            $"get_allocated_bytes={getAllocated} threshold_bytes={allocationThreshold} source_seekable=false");
    }

    [Fact]
    public async Task Profiles_with_different_prefixes_are_isolated_in_same_bucket()
    {
        await using var providerA = CreateProvider(CreateProfile("hospital-a/isolated/", "profile-a"));
        await using var providerB = CreateProvider(CreateProfile("hospital-b/isolated/", "profile-b"));
        var bytesA = "tenant-a-content"u8.ToArray();
        var bytesB = "tenant-b-content-longer"u8.ToArray();

        var putA = await providerA.PutAsync(new S3PutRequest("same/key.bin", new MemoryStream(bytesA), bytesA.Length));
        var putB = await providerB.PutAsync(new S3PutRequest("same/key.bin", new MemoryStream(bytesB), bytesB.Length));

        Assert.NotEqual(putA.Key, putB.Key);
        Assert.Equal("hospital-a/isolated/same/key.bin", putA.Key);
        Assert.Equal("hospital-b/isolated/same/key.bin", putB.Key);
        var getA = await providerA.GetAsync("same/key.bin");
        var getB = await providerB.GetAsync("same/key.bin");
        Assert.NotNull(getA);
        Assert.NotNull(getB);
        await using (getA!)
        await using (getB!)
        {
            Assert.Equal(bytesA, await ReadBytesAsync(getA.Content));
            Assert.Equal(bytesB, await ReadBytesAsync(getB.Content));
        }
        output.WriteLine($"S3_PREFIX_ISOLATION=PASS key_a={putA.Key} key_b={putB.Key}");
    }

    [Fact]
    public async Task Invalid_object_keys_and_arguments_are_rejected()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/validation/"));
        string[] invalidKeys =
        [
            "/absolute", "trailing/", "../escape", "a/../b", "a//b", "a\\b", "bad\u0001name",
            new string('a', 1100),
        ];
        foreach (var key in invalidKeys)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => provider.HeadAsync(key));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.GetAsync(key));
            await Assert.ThrowsAsync<ArgumentException>(() => provider.ExistsAsync(key));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                provider.PutAsync(new S3PutRequest(key, Stream.Null, 0)));
        }

        Assert.Throws<ArgumentException>(() => new S3PutRequest("", Stream.Null, 0));
        Assert.Throws<ArgumentNullException>(() => new S3PutRequest("valid.bin", null!, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new S3PutRequest("valid.bin", Stream.Null, -1));
        Assert.Throws<ArgumentException>(() => new S3PutRequest("valid.bin", Stream.Null, 0, " "));
        Assert.Throws<ArgumentException>(() => new S3ProviderCredentials(" ", "secret"));
        Assert.Throws<ArgumentException>(() => new S3ProviderCredentials("access", " "));
        var credentials = new S3ProviderCredentials("access-example", "secret-example");
        Assert.Equal("S3ProviderCredentials(REDACTED)", credentials.ToString());
        Assert.DoesNotContain("access-example", credentials.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-example", credentials.ToString(), StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>(() => _factory.Create(null!, credentials));
        Assert.Throws<ArgumentNullException>(() => _factory.Create(CreateProfile("p/"), null!));
    }

    private IS3Provider CreateProvider(StorageProfile profile) =>
        _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));

    private StorageProfile CreateProfile(string keyPrefix, string name = "contract-profile") =>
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

    private static async Task<byte[]> HashAsync(Stream stream)
    {
        await using (stream)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
            try
            {
                int read;
                while ((read = await stream.ReadAsync(buffer, CancellationToken.None)) > 0)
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

    private static async Task<byte[]> ReadBytesAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    private static async Task<long> ReadAllBytesAsync(Stream stream)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            long total = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, CancellationToken.None)) > 0)
            {
                total += read;
            }
            return total;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}

/// <summary>确定性生成字节的非可寻址流，用于验证 Provider 不会要求 Seek 或缓冲整个对象。</summary>
internal sealed class PatternStream : Stream
{
    private readonly long _length;
    private readonly uint _seed;
    private readonly bool _seekable;
    private long _position;

    public PatternStream(long length, uint seed, bool seekable)
    {
        _length = length;
        _seed = seed;
        _seekable = seekable;
    }

    public override bool CanRead => true;
    public override bool CanSeek => _seekable;
    public override bool CanWrite => false;
    public override long Length => _seekable ? _length : throw new NotSupportedException("非可寻址测试流禁止访问 Length。");

    public override long Position
    {
        get => _seekable ? _position : throw new NotSupportedException("非可寻址测试流禁止访问 Position。");
        set
        {
            if (!_seekable) throw new NotSupportedException();
            _position = value;
        }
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

    public override long Seek(long offset, SeekOrigin origin)
    {
        if (!_seekable) throw new NotSupportedException("非可寻址测试流禁止 Seek。");
        _position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => _position + offset,
            SeekOrigin.End => _length + offset,
            _ => throw new ArgumentOutOfRangeException(nameof(origin)),
        };
        return _position;
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private int Fill(Span<byte> destination)
    {
        var count = (int)Math.Min(destination.Length, _length - _position);
        for (var i = 0; i < count; i++)
        {
            var position = _position + i;
            destination[i] = (byte)(((position * 31) + _seed) & 0xFF);
        }
        _position += count;
        return count;
    }
}
