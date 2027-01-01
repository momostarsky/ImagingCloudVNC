using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Amazon.S3;
using Amazon.S3.Model;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.Objects;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>
/// CVNA-M1-T04-S02：条件写（If-Match/If-None-Match）、写一次不可变保护与版本固定读取契约测试（本地 MinIO 等价环境）。
/// 覆盖 TC-STO-005/010/011：ETag 与 SHA-256 严格区分、条件冲突稳定错误、版本固定读取/缺失/DeleteMarker/哈希校验。
/// </summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T04-S02")]
public sealed class S3ConditionalVersionContractTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string KmsKeyId =
        "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";
    private const string KmsAlgVersion = "aws:kms";
    private readonly AmazonS3ProviderFactory _factory = new();
    private readonly StorageObjectStore _store = new();

    [Fact]
    public async Task TcSto005_sha256_comes_from_streamed_bytes_never_from_etag_including_multipart_etag()
    {
        var profile = CreateProfile(fixture.Bucket, $"hospital-a/sto005-{Guid.NewGuid():N}/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var payload = Encoding.UTF8.GetBytes("TC-STO-005 single put payload: ETag must never substitute SHA-256");
        var expectedSha256 = Convert.ToHexStringLower(SHA256.HashData(payload));

        var metadata = await _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(payload),
            payload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            declaredSha256: expectedSha256);

        Assert.Equal(expectedSha256, metadata.Sha256);
        Assert.Equal(64, metadata.Sha256.Length);
        Assert.NotEqual(metadata.Sha256, metadata.ETag);
        Assert.DoesNotContain("-", metadata.ETag, StringComparison.Ordinal);
        Assert.Equal(StorageObjectVersionIds.InternalFixedV1, metadata.ObjectVersionId);

        await using (var read = await _store.OpenFixedVersionAsync(metadata, provider))
        {
            Assert.NotNull(read);
            var actual = await ReadBytesAsync(read!.Content);
            Assert.True(read.IntegrityVerified);
            Assert.Equal(payload, actual);
            Assert.Equal(expectedSha256, Convert.ToHexStringLower(SHA256.HashData(actual)));
        }

        var multipartObjectId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var multipartKey = $"tenants/{TenantId:D}/objects/{multipartObjectId:D}";
        const int multipartSize = 6 * 1024 * 1024;
        var multipartBytes = new byte[multipartSize];
        new Random(5005).NextBytes(multipartBytes);
        var multipartSha256 = Convert.ToHexStringLower(SHA256.HashData(multipartBytes));
        S3PutResult multipartPut;
        using (var source = new MemoryStream(multipartBytes, writable: false))
        {
            multipartPut = await provider.PutMultipartAsync(new S3MultipartPutRequest(
                multipartKey,
                source,
                S3MultipartConstraints.MinPartSizeBytes));
        }

        Assert.Matches(new Regex("^[0-9A-Fa-f]{32}-2\\z"), multipartPut.ETag);
        Assert.NotEqual(multipartSha256, multipartPut.ETag);
        var multipartMetadata = StorageObject.Create(
            profile,
            multipartObjectId,
            StorageObjectVersionIds.InternalFixedV1,
            multipartSize,
            multipartSha256,
            multipartPut.ETag!,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 8, 0, 0, TimeSpan.Zero));
        var multipartRelativeKey = multipartMetadata.ObjectKey[profile.KeyPrefix.Length..];
        Assert.Equal(multipartSha256, multipartMetadata.Sha256);
        Assert.NotEqual(multipartMetadata.Sha256, multipartMetadata.ETag);

        await using (var multipartRead = await _store.OpenFixedVersionAsync(multipartMetadata, provider))
        {
            Assert.NotNull(multipartRead);
            var actual = await ReadBytesAsync(multipartRead!.Content);
            Assert.True(multipartRead.IntegrityVerified);
            Assert.Equal(multipartSha256, Convert.ToHexStringLower(SHA256.HashData(actual)));
        }

        output.WriteLine(
            $"TC_STO_005=PASS single_etag={metadata.ETag} single_sha256={metadata.Sha256} " +
            $"multipart_etag={multipartPut.ETag} multipart_sha256={multipartSha256} " +
            $"multipart_etag_suffix=-2 multipart_relative_key={multipartRelativeKey} etag_as_sha256=false");
    }

    [Fact]
    public async Task TcSto010_write_once_conflict_returns_standard_error_and_never_overwrites_committed_bytes()
    {
        var profile = CreateProfile(fixture.Bucket, $"hospital-a/sto010-{Guid.NewGuid():N}/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        var original = Encoding.UTF8.GetBytes("committed-v1-bytes-must-never-be-overwritten");
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(original));

        var metadata = await _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(original),
            original.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null);

        var overwritePayload = Encoding.UTF8.GetBytes("attempted-overwrite-bytes");
        var conflict = await Assert.ThrowsAsync<StorageObjectStoreException>(() => _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(overwritePayload),
            overwritePayload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null));

        Assert.Equal(StorageObjectStoreErrorCodes.Conflict, conflict.ErrorCode);
        var providerError = Assert.IsType<S3ProviderException>(conflict.InnerException);
        Assert.Equal(S3ErrorCategory.Conflict, providerError.Category);
        Assert.False(providerError.IsRetryable);
        Assert.Contains(providerError.StatusCode, new int?[] { 409, 412 });

        var relativeKey = metadata.ObjectKey[profile.KeyPrefix.Length..];
        var head = await provider.HeadAsync(relativeKey);
        Assert.NotNull(head);
        Assert.Equal(metadata.ETag, head!.ETag);
        Assert.Equal(original.Length, head.ContentLength);

        await using var read = await _store.OpenFixedVersionAsync(metadata, provider);
        Assert.NotNull(read);
        var stored = await ReadBytesAsync(read!.Content);
        Assert.True(read.IntegrityVerified);
        Assert.Equal(original, stored);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(stored)));
        output.WriteLine(
            $"TC_STO_010_WRITE_ONCE=PASS error_code={conflict.ErrorCode} provider_category={providerError.Category} " +
            $"status={providerError.StatusCode} committed_etag={metadata.ETag} original_preserved=true " +
            $"sha256={metadata.Sha256}");
    }

    [Fact]
    public async Task TcSto010_versioned_bucket_conditional_update_requires_matching_etag_and_preserves_versions()
    {
        var bucket = await CreateVersionedBucketAsync();
        var profile = CreateProfile(bucket, "hospital-a/versioned/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.Parse("77777777-7777-7777-7777-777777777777");
        var v1Bytes = Encoding.UTF8.GetBytes("versioned-v1-bytes");
        var v2Bytes = Encoding.UTF8.GetBytes("versioned-v2-bytes-with-different-length");
        var v1Sha = Convert.ToHexStringLower(SHA256.HashData(v1Bytes));
        var v2Sha = Convert.ToHexStringLower(SHA256.HashData(v2Bytes));

        var v1Metadata = await _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(v1Bytes),
            v1Bytes.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null);
        Assert.NotEqual(StorageObjectVersionIds.InternalFixedV1, v1Metadata.ObjectVersionId);
        var relativeKey = v1Metadata.ObjectKey[profile.KeyPrefix.Length..];

        var v2Put = await provider.PutAsync(new S3PutRequest(
            relativeKey,
            new MemoryStream(v2Bytes),
            v2Bytes.Length,
            "application/dicom",
            conditions: S3WriteConditions.IfMatchETag(v1Metadata.ETag)));
        Assert.NotNull(v2Put.VersionId);
        Assert.NotEqual(v1Metadata.ObjectVersionId, v2Put.VersionId);
        Assert.NotEqual(v1Metadata.ETag, v2Put.ETag);

        var v2Metadata = StorageObject.Create(
            profile,
            objectId,
            v2Put.VersionId!,
            v2Bytes.Length,
            v2Sha,
            v2Put.ETag!,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 8, 1, 0, TimeSpan.Zero));

        var stalePayload = Encoding.UTF8.GetBytes("stale-v3-must-fail");
        var staleCondition = await Assert.ThrowsAsync<S3ProviderException>(() => provider.PutAsync(new S3PutRequest(
            relativeKey,
            new MemoryStream(stalePayload),
            stalePayload.Length,
            "application/dicom",
            conditions: S3WriteConditions.IfMatchETag(v1Metadata.ETag))));
        Assert.Equal(S3ErrorCategory.Conflict, staleCondition.Category);
        Assert.False(staleCondition.IsRetryable);
        Assert.Contains(staleCondition.StatusCode, new int?[] { 409, 412 });

        var secondWritePayload = Encoding.UTF8.GetBytes("write-once-on-existing-key");
        var writeOnceConflict = await Assert.ThrowsAsync<S3ProviderException>(() => provider.PutAsync(new S3PutRequest(
            relativeKey,
            new MemoryStream(secondWritePayload),
            secondWritePayload.Length,
            "application/dicom",
            conditions: S3WriteConditions.WriteOnce)));
        Assert.Equal(S3ErrorCategory.Conflict, writeOnceConflict.Category);

        var latest = await provider.HeadAsync(relativeKey);
        Assert.Equal(v2Put.ETag, latest!.ETag);
        Assert.Equal(v2Bytes.Length, latest.ContentLength);

        await using (var v1Read = await _store.OpenFixedVersionAsync(v1Metadata, provider))
        {
            Assert.NotNull(v1Read);
            var actual = await ReadBytesAsync(v1Read!.Content);
            Assert.True(v1Read.IntegrityVerified);
            Assert.Equal(v1Bytes, actual);
            Assert.Equal(v1Sha, Convert.ToHexStringLower(SHA256.HashData(actual)));
        }

        await using (var v2Read = await _store.OpenFixedVersionAsync(v2Metadata, provider))
        {
            Assert.NotNull(v2Read);
            var actual = await ReadBytesAsync(v2Read!.Content);
            Assert.True(v2Read.IntegrityVerified);
            Assert.Equal(v2Bytes, actual);
            Assert.Equal(v2Sha, Convert.ToHexStringLower(SHA256.HashData(actual)));
            Assert.Equal(v2Metadata.ObjectVersionId, v2Read.Info.VersionId);
        }

        output.WriteLine(
            $"TC_STO_010_VERSIONED=PASS v1_etag={v1Metadata.ETag} v1_version={v1Metadata.ObjectVersionId} " +
            $"v2_etag={v2Put.ETag} v2_version={v2Put.VersionId} stale_status={staleCondition.StatusCode} " +
            $"write_once_status={writeOnceConflict.StatusCode} latest_etag={latest.ETag} versions_isolated=true");
    }

    [Fact]
    public async Task TcSto011_fixed_version_read_rejects_missing_version_delete_marker_and_hash_mismatch()
    {
        var bucket = await CreateVersionedBucketAsync();
        var profile = CreateProfile(bucket, "hospital-a/sto011/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.Parse("88888888-8888-8888-8888-888888888888");
        var v1Bytes = Encoding.UTF8.GetBytes("sto011-fixed-v1-bytes");
        var v2Bytes = Encoding.UTF8.GetBytes("sto011-fixed-v2-bytes-longer");
        var v1Sha = Convert.ToHexStringLower(SHA256.HashData(v1Bytes));

        var v1Metadata = await _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(v1Bytes),
            v1Bytes.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null);
        var relativeKey = v1Metadata.ObjectKey[profile.KeyPrefix.Length..];
        var v2Put = await provider.PutAsync(new S3PutRequest(
            relativeKey,
            new MemoryStream(v2Bytes),
            v2Bytes.Length,
            "application/dicom",
            conditions: S3WriteConditions.IfMatchETag(v1Metadata.ETag)));

        var missingVersionId = "00000000-0000-0000-0000-000000000000";
        var missingMetadata = StorageObject.Create(
            profile,
            objectId,
            missingVersionId,
            v1Bytes.Length,
            v1Sha,
            v1Metadata.ETag,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 8, 2, 0, TimeSpan.Zero));
        var missing = await _store.OpenFixedVersionAsync(missingMetadata, provider);
        Assert.Null(missing);
        Assert.Null(await provider.GetAsync(relativeKey, missingVersionId));
        Assert.Null(await provider.HeadAsync(relativeKey, missingVersionId));

        using var client = fixture.CreateClient();
        var deleteResponse = await client.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = bucket,
            Key = v1Metadata.ObjectKey,
        });
        Assert.Equal("true", deleteResponse.DeleteMarker, ignoreCase: true);
        Assert.False(string.IsNullOrWhiteSpace(deleteResponse.VersionId));
        var deleteMarkerId = deleteResponse.VersionId!;
        Assert.Null(await provider.HeadAsync(relativeKey, deleteMarkerId));
        Assert.Null(await provider.GetAsync(relativeKey, deleteMarkerId));

        var deleteMarkerMetadata = StorageObject.Create(
            profile,
            objectId,
            deleteMarkerId,
            v1Bytes.Length,
            v1Sha,
            v1Metadata.ETag,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 8, 3, 0, TimeSpan.Zero));
        Assert.Null(await _store.OpenFixedVersionAsync(deleteMarkerMetadata, provider));

        await using (var v1Read = await _store.OpenFixedVersionAsync(v1Metadata, provider))
        {
            Assert.NotNull(v1Read);
            var actual = await ReadBytesAsync(v1Read!.Content);
            Assert.True(v1Read.IntegrityVerified);
            Assert.Equal(v1Bytes, actual);
            Assert.Equal(v1Sha, Convert.ToHexStringLower(SHA256.HashData(actual)));
        }

        var wrongHashMetadata = StorageObject.Create(
            profile,
            objectId,
            v1Metadata.ObjectVersionId,
            v1Bytes.Length,
            new string('b', 64),
            v1Metadata.ETag,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 8, 4, 0, TimeSpan.Zero));
        await using var wrongHashRead = await _store.OpenFixedVersionAsync(wrongHashMetadata, provider);
        Assert.NotNull(wrongHashRead);
        var integrityError = await Assert.ThrowsAsync<StorageObjectStoreException>(
            () => ReadBytesAsync(wrongHashRead!.Content));
        Assert.Equal(StorageObjectStoreErrorCodes.IntegrityMismatch, integrityError.ErrorCode);
        Assert.False(wrongHashRead!.IntegrityVerified);

        output.WriteLine(
            $"TC_STO_011=PASS v1_version={v1Metadata.ObjectVersionId} v2_version={v2Put.VersionId} " +
            $"missing_version_null=true delete_marker_version={deleteMarkerId} delete_marker_null=true " +
            $"v1_hash_verified=true wrong_hash_error={integrityError.ErrorCode}");
    }

    [Fact]
    public async Task TcSto010_multipart_complete_honors_write_once_condition()
    {
        var profile = CreateProfile(fixture.Bucket, $"hospital-a/sto010-mp-{Guid.NewGuid():N}/");
        await using var provider = CreateProvider(profile);
        const int size = 5 * 1024 * 1024 + 2048;
        var bytes = new byte[size];
        new Random(5010).NextBytes(bytes);
        const string key = "multipart-write-once.bin";

        S3PutResult first;
        using (var source = new MemoryStream(bytes, writable: false))
        {
            first = await provider.PutMultipartAsync(new S3MultipartPutRequest(
                key,
                source,
                conditions: S3WriteConditions.WriteOnce));
        }

        var overwrite = await Assert.ThrowsAsync<S3ProviderException>(async () =>
        {
            using var source = new MemoryStream(bytes, writable: false);
            await provider.PutMultipartAsync(new S3MultipartPutRequest(
                key,
                source,
                conditions: S3WriteConditions.WriteOnce));
        });
        Assert.Equal(S3ErrorCategory.Conflict, overwrite.Category);
        Assert.False(overwrite.IsRetryable);
        Assert.Contains(overwrite.StatusCode, new int?[] { 409, 412 });

        var head = await provider.HeadAsync(key);
        Assert.Equal(first.ETag, head!.ETag);
        Assert.Equal(size, head.ContentLength);
        output.WriteLine(
            $"TC_STO_010_MULTIPART=PASS etag={first.ETag} conflict_category={overwrite.Category} " +
            $"conflict_status={overwrite.StatusCode} original_preserved=true");
    }

    private async Task<string> CreateVersionedBucketAsync()
    {
        var bucket = $"cvna-ver-{Guid.NewGuid():N}"[..30];
        using var client = fixture.CreateClient();
        await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        await client.PutBucketVersioningAsync(new PutBucketVersioningRequest
        {
            BucketName = bucket,
            VersioningConfig = new S3BucketVersioningConfig { Status = VersionStatus.Enabled },
        });
        return bucket;
    }

    private IS3Provider CreateProvider(StorageProfile profile) =>
        _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));

    private StorageProfile CreateProfile(string bucket, string keyPrefix, string name = "conditional-profile") =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            name,
            StorageProviderType.S3,
            fixture.Endpoint,
            fixture.Region,
            bucket,
            keyPrefix,
            "env://CLOUDVNA_S3_TEST_SECRET_REF",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);

    private static async Task<byte[]> ReadBytesAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }
}
