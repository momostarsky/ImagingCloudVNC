using System.Security.Cryptography;
using System.Text;
using CloudVNA.Modules.Storage.Application.Objects;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T04-S02：条件写、写一次冲突错误与版本固定读取单元测试（TC-STO-005/010/011）。</summary>
[Trait("Requirement", "CVNA-M1-T04-S02")]
public sealed class StorageObjectStoreTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid ObjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private const string KmsKeyId =
        "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";
    private const string RelativeKey = "tenants/11111111-1111-1111-1111-111111111111/objects/33333333-3333-3333-3333-333333333333";

    [Fact]
    public async Task Write_once_streams_sha256_and_never_uses_etag_as_sha256()
    {
        var payload = Encoding.UTF8.GetBytes("DICOM pixel bytes for write-once immutability");
        var expectedSha256 = Convert.ToHexStringLower(SHA256.HashData(payload));
        var provider = new FakeS3Provider
        {
            NextPutETag = "098f6bcd4621d373cade4e832627b4f6",
            NextPutVersionId = "version-1",
        };
        var store = new StorageObjectStore(new FixedTimeProvider(new DateTimeOffset(2027, 1, 1, 8, 0, 0, TimeSpan.Zero)));

        var metadata = await store.WriteOnceAsync(
            CreateProfile(),
            provider,
            ObjectId,
            new MemoryStream(payload),
            payload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null,
            declaredSha256: expectedSha256);

        Assert.Equal(expectedSha256, metadata.Sha256);
        Assert.Equal("098f6bcd4621d373cade4e832627b4f6", metadata.ETag);
        Assert.NotEqual(metadata.Sha256, metadata.ETag);
        Assert.Equal("version-1", metadata.ObjectVersionId);
        Assert.Equal($"hospital-a/prod/{RelativeKey}", metadata.ObjectKey);
        Assert.NotNull(provider.LastPutRequest);
        Assert.Equal(RelativeKey, provider.LastPutRequest!.ObjectKey);
        Assert.Equal(S3WriteConditions.AnyETag, provider.LastPutRequest.Conditions?.IfNoneMatch);
        Assert.Null(provider.LastPutRequest.Conditions?.IfMatch);
    }

    [Fact]
    public async Task Write_once_to_existing_key_returns_conflict_and_preserves_committed_bytes()
    {
        var original = Encoding.UTF8.GetBytes("committed-original-bytes");
        var provider = new FakeS3Provider();
        provider.Seed(RelativeKey, original, "original-etag", "version-1");
        var store = new StorageObjectStore();

        var exception = await Assert.ThrowsAsync<StorageObjectStoreException>(() => store.WriteOnceAsync(
            CreateProfile(),
            provider,
            ObjectId,
            new MemoryStream(Encoding.UTF8.GetBytes("attempted-overwrite")),
            19,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null));

        Assert.Equal(StorageObjectStoreErrorCodes.Conflict, exception.ErrorCode);
        var providerError = Assert.IsType<S3ProviderException>(exception.InnerException);
        Assert.Equal(S3ErrorCategory.Conflict, providerError.Category);
        Assert.Equal(412, providerError.StatusCode);
        Assert.False(providerError.IsRetryable);
        Assert.Equal(original, provider.LatestBytes(RelativeKey));
    }

    [Fact]
    public async Task Write_once_rejects_declared_sha256_and_length_mismatch()
    {
        var payload = Encoding.UTF8.GetBytes("payload-for-integrity-check");
        var store = new StorageObjectStore();

        var shaException = await Assert.ThrowsAsync<StorageObjectStoreException>(() => store.WriteOnceAsync(
            CreateProfile(),
            new FakeS3Provider(),
            ObjectId,
            new MemoryStream(payload),
            payload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null,
            declaredSha256: new string('0', 64)));
        Assert.Equal(StorageObjectStoreErrorCodes.IntegrityMismatch, shaException.ErrorCode);

        var lengthException = await Assert.ThrowsAsync<StorageObjectStoreException>(() => store.WriteOnceAsync(
            CreateProfile(),
            new FakeS3Provider(),
            ObjectId,
            new MemoryStream(payload),
            payload.Length + 3,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null));
        Assert.Equal(StorageObjectStoreErrorCodes.IntegrityMismatch, lengthException.ErrorCode);
    }

    [Fact]
    public async Task Fixed_version_read_passes_object_version_id_and_verifies_streamed_sha256()
    {
        var v1 = Encoding.UTF8.GetBytes("version-v1-bytes");
        var v2 = Encoding.UTF8.GetBytes("version-v2-should-not-be-read");
        var v1Sha = Convert.ToHexStringLower(SHA256.HashData(v1));
        var provider = new FakeS3Provider();
        provider.SeedVersion(RelativeKey, "v1-id", v1, "etag-v1");
        provider.SeedVersion(RelativeKey, "v2-id", v2, "etag-v2");
        var metadata = CreateMetadata(v1Sha, v1.Length, "etag-v1", "v1-id");
        var store = new StorageObjectStore();

        await using var result = await store.OpenFixedVersionAsync(metadata, provider);
        Assert.NotNull(result);
        Assert.Equal("v1-id", provider.LastGetVersionId);
        Assert.False(result!.IntegrityVerified);
        using var buffer = new MemoryStream();
        await result.Content.CopyToAsync(buffer);
        Assert.True(result.IntegrityVerified);
        Assert.Equal(v1, buffer.ToArray());
        Assert.Equal(v1Sha, result.Metadata.Sha256);

        provider.CorruptVersion(RelativeKey, "v1-id", Encoding.UTF8.GetBytes("corrupted-byte!!"));
        await using var corrupted = await store.OpenFixedVersionAsync(metadata, provider);
        Assert.NotNull(corrupted);
        var exception = await Assert.ThrowsAsync<StorageObjectStoreException>(async () =>
        {
            using var sink = new MemoryStream();
            await corrupted!.Content.CopyToAsync(sink);
        });
        Assert.Equal(StorageObjectStoreErrorCodes.IntegrityMismatch, exception.ErrorCode);
    }

    [Fact]
    public async Task Missing_version_or_delete_marker_returns_null_and_hash_mismatch_is_rejected()
    {
        var payload = Encoding.UTF8.GetBytes("versioned-content");
        var sha = Convert.ToHexStringLower(SHA256.HashData(payload));
        var provider = new FakeS3Provider();
        provider.SeedVersion(RelativeKey, "v1-id", payload, "etag-v1");
        var store = new StorageObjectStore();

        var missing = await store.OpenFixedVersionAsync(
            CreateMetadata(sha, payload.Length, "etag-v1", "missing-version"),
            provider);
        Assert.Null(missing);

        var deleteMarker = await store.OpenFixedVersionAsync(
            CreateMetadata(sha, payload.Length, "etag-v1", "delete-marker-v2"),
            provider);
        Assert.Null(deleteMarker);

        var wrongHash = CreateMetadata(new string('a', 64), payload.Length, "etag-v1", "v1-id");
        await using var result = await store.OpenFixedVersionAsync(wrongHash, provider);
        Assert.NotNull(result);
        var exception = await Assert.ThrowsAsync<StorageObjectStoreException>(async () =>
        {
            using var sink = new MemoryStream();
            await result!.Content.CopyToAsync(sink);
        });
        Assert.Equal(StorageObjectStoreErrorCodes.IntegrityMismatch, exception.ErrorCode);
    }

    [Fact]
    public async Task Internal_fixed_version_reads_latest_and_detects_drift_and_conditions_validate()
    {
        var payload = Encoding.UTF8.GetBytes("unversioned-content");
        var sha = Convert.ToHexStringLower(SHA256.HashData(payload));
        var provider = new FakeS3Provider();
        provider.Seed(RelativeKey, payload, "etag-fixed", versionId: null);
        var metadata = CreateMetadata(sha, payload.Length, "etag-fixed", StorageObjectVersionIds.InternalFixedV1);
        var store = new StorageObjectStore();

        await using (var result = await store.OpenFixedVersionAsync(metadata, provider))
        {
            Assert.NotNull(result);
            Assert.Null(provider.LastGetVersionId);
            using var buffer = new MemoryStream();
            await result!.Content.CopyToAsync(buffer);
            Assert.True(result.IntegrityVerified);
        }

        provider.Seed(RelativeKey, Encoding.UTF8.GetBytes("drifted-content"), "etag-drifted", versionId: null);
        var drift = await Assert.ThrowsAsync<StorageObjectStoreException>(
            () => store.OpenFixedVersionAsync(metadata, provider));
        Assert.Equal(StorageObjectStoreErrorCodes.IntegrityMismatch, drift.ErrorCode);

        var ifMatch = S3WriteConditions.IfMatchETag("\"etag-fixed\"");
        Assert.Equal("etag-fixed", ifMatch.IfMatch);
        Assert.Null(ifMatch.IfNoneMatch);
        Assert.Equal("*", S3WriteConditions.WriteOnce.IfNoneMatch);
        Assert.Throws<ArgumentException>(() => S3WriteConditions.IfMatchETag("*"));
        Assert.Throws<ArgumentException>(() => S3WriteConditions.IfMatchETag("bad etag"));
    }

    private static StorageProfile CreateProfile() =>
        StorageProfile.Create(
            TenantId,
            ProfileId,
            "primary",
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            "cvna-e1-primary",
            "hospital-a/prod/",
            "vault://kv/cvna/storage",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);

    private static StorageObject CreateMetadata(string sha256, long byteSize, string etag, string versionId) =>
        StorageObject.Create(
            CreateProfile(),
            ObjectId,
            versionId,
            byteSize,
            sha256,
            etag,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 8, 0, 0, TimeSpan.Zero));

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FakeS3Provider : IS3Provider
    {
        private readonly Dictionary<string, List<StoredVersion>> _versions =
            new(StringComparer.Ordinal);
        private int _etagCounter;

        public string BucketName => "cvna-e1-primary";

        public string? NextPutETag { get; set; }

        public string? NextPutVersionId { get; set; }

        public S3PutRequest? LastPutRequest { get; private set; }

        public string? LastGetVersionId { get; private set; }

        public void Seed(string key, byte[] bytes, string etag, string? versionId)
        {
            _versions[key] = [new StoredVersion(bytes.ToArray(), etag, versionId)];
        }

        public void SeedVersion(string key, string versionId, byte[] bytes, string etag)
        {
            if (!_versions.TryGetValue(key, out var list))
            {
                list = [];
                _versions[key] = list;
            }

            list.RemoveAll(item => string.Equals(item.VersionId, versionId, StringComparison.Ordinal));
            list.Add(new StoredVersion(bytes.ToArray(), etag, versionId));
        }

        public void CorruptVersion(string key, string versionId, byte[] bytes)
        {
            var item = _versions[key].Single(version => string.Equals(version.VersionId, versionId, StringComparison.Ordinal));
            item.Bytes = bytes.ToArray();
        }

        public byte[] LatestBytes(string key) => _versions[key][^1].Bytes.ToArray();

        public async Task<S3PutResult> PutAsync(S3PutRequest request, CancellationToken cancellationToken = default)
        {
            LastPutRequest = request;
            using var buffer = new MemoryStream();
            await request.Content.CopyToAsync(buffer, cancellationToken);
            var bytes = buffer.ToArray();

            var exists = _versions.TryGetValue(request.ObjectKey, out var versions) && versions.Count > 0;
            if (request.Conditions?.IfNoneMatch == S3WriteConditions.AnyETag && exists)
            {
                throw new S3ProviderException("PutObject", S3ErrorCategory.Conflict, false, 1, 412, "PreconditionFailed");
            }

            if (request.Conditions?.IfMatch is not null
                && (!exists || !string.Equals(versions![^1].ETag, request.Conditions.IfMatch, StringComparison.Ordinal)))
            {
                throw new S3ProviderException("PutObject", S3ErrorCategory.Conflict, false, 1, 412, "PreconditionFailed");
            }

            var etag = NextPutETag ?? $"fake-etag-{++_etagCounter}";
            var versionId = NextPutVersionId;
            if (!_versions.TryGetValue(request.ObjectKey, out versions))
            {
                versions = [];
                _versions[request.ObjectKey] = versions;
            }

            versions.Add(new StoredVersion(bytes, etag, versionId));
            return new S3PutResult(request.ObjectKey, bytes.Length, etag, versionId);
        }

        public Task<S3ObjectContent?> GetAsync(
            string objectKey,
            string? versionId = null,
            CancellationToken cancellationToken = default)
        {
            LastGetVersionId = versionId;
            var version = FindVersion(objectKey, versionId);
            if (version is null)
            {
                return Task.FromResult<S3ObjectContent?>(null);
            }

            var content = new MemoryStream(version.Bytes.ToArray(), writable: false);
            return Task.FromResult<S3ObjectContent?>(new S3ObjectContent(
                new S3ObjectInfo(objectKey, version.Bytes.Length, version.ETag, "application/dicom", version.VersionId, new Dictionary<string, string>()),
                content,
                () =>
                {
                    content.Dispose();
                    return ValueTask.CompletedTask;
                }));
        }

        public Task<S3ObjectInfo?> HeadAsync(
            string objectKey,
            string? versionId = null,
            CancellationToken cancellationToken = default)
        {
            var version = FindVersion(objectKey, versionId);
            return Task.FromResult(version is null
                ? null
                : new S3ObjectInfo(objectKey, version.Bytes.Length, version.ETag, "application/dicom", version.VersionId, new Dictionary<string, string>()));
        }

        public Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(_versions.TryGetValue(objectKey, out var versions) && versions.Count > 0);

        public Task<S3MultipartUpload> InitiateMultipartUploadAsync(S3MultipartInitiateRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3UploadedPart> UploadPartAsync(S3UploadPartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3PutResult> CompleteMultipartUploadAsync(S3CompleteMultipartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task AbortMultipartUploadAsync(string objectKey, string uploadId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<S3PutResult> PutMultipartAsync(S3MultipartPutRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private StoredVersion? FindVersion(string key, string? versionId)
        {
            if (!_versions.TryGetValue(key, out var versions) || versions.Count == 0)
            {
                return null;
            }

            if (versionId is null)
            {
                return versions[^1];
            }

            if (string.Equals(versionId, "delete-marker-v2", StringComparison.Ordinal))
            {
                return null;
            }

            return versions.LastOrDefault(item => string.Equals(item.VersionId, versionId, StringComparison.Ordinal));
        }

        private sealed class StoredVersion(byte[] bytes, string eTag, string? versionId)
        {
            public byte[] Bytes { get; set; } = bytes;

            public string ETag { get; } = eTag;

            public string? VersionId { get; } = versionId;
        }
    }
}
