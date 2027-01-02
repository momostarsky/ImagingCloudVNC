using System.Security.Cryptography;
using System.Text;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>CVNA-M1-T05-S02：SSE-KMS 上传/读取路径在本地 MinIO 等价环境的端到端契约测试（TC-STO-004/012 相关）。</summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T05-S02")]
public sealed class SseKmsStorageContractTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task TcSto012_sse_kms_put_head_get_roundtrip_records_key_and_raw_storage_is_not_plaintext()
    {
        var keyId = Environment.GetEnvironmentVariable("CLOUDVNA_S3_TEST_KMS_KEY_ID") is { Length: > 0 } value
            ? value
            : "alias/cvna-contract";
        var dataDir = Environment.GetEnvironmentVariable("CLOUDVNA_S3_TEST_MINIO_DATA_DIR") is { Length: > 0 } dir
            ? dir
            : throw new InvalidOperationException("缺少 CLOUDVNA_S3_TEST_MINIO_DATA_DIR；请通过 scripts/storage/run-s3-provider-contract-tests.sh 运行。");
        var profile = CreateProfile(fixture.Endpoint, fixture.Bucket, keyId, "s02-minio-profile");
        await using var provider = _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));
        var service = new SseKmsStorageService(profile, provider);
        var marker = $"T05S02_ENC_MARKER_{Guid.NewGuid():N}";
        var payload = Encoding.UTF8.GetBytes($"{marker}:{new string('A', 4096)}");
        var expectedSha256 = Convert.ToHexString(SHA256.HashData(payload));
        var key = $"s02/{Guid.NewGuid():N}.dcm";

        var put = await service.PutAsync(new S3PutRequest(
            key,
            new MemoryStream(payload),
            payload.Length,
            "application/dicom",
            new Dictionary<string, string> { ["cvna-requirement"] = "CVNA-M1-T05-S02" }));

        var head = await service.HeadAsync(key, put.VersionId);
        Assert.NotNull(head);
        Assert.Equal("aws:kms", head!.ServerSideEncryption);
        Assert.True(IsSameKeyMetadata(head.KmsKeyId, keyId), $"unexpected KmsKeyId metadata: {head.KmsKeyId}");
        Assert.Equal(payload.Length, head.ContentLength);
        Assert.Equal("CVNA-M1-T05-S02", head.Metadata["cvna-requirement"]);

        await using (var content = await service.OpenAsync(key, put.VersionId))
        {
            Assert.NotNull(content);
            using var buffer = new MemoryStream();
            await content!.Content.CopyToAsync(buffer);
            var bytes = buffer.ToArray();
            Assert.Equal(payload, bytes);
            Assert.Equal(expectedSha256, Convert.ToHexString(SHA256.HashData(bytes)));
        }

        await using (var native = await provider.GetAsync(key, put.VersionId))
        {
            Assert.NotNull(native);
            Assert.Equal("aws:kms", native!.Info.ServerSideEncryption);
            Assert.True(IsSameKeyMetadata(native.Info.KmsKeyId, keyId), $"unexpected KmsKeyId metadata: {native.Info.KmsKeyId}");
            using var reader = new StreamReader(native.Content);
            Assert.StartsWith(marker, await reader.ReadToEndAsync(), StringComparison.Ordinal);
        }

        var (encryptedScanned, encryptedFound) = await ScanDataDirectoryAsync(dataDir, marker);
        Assert.True(encryptedScanned > 0, "MinIO data directory should contain persisted object files.");
        Assert.False(encryptedFound, "SSE-KMS persisted object files must not contain the plaintext marker.");
        output.WriteLine(
            $"T05S02_SSE_KMS_ROUNDTRIP=PASS key_ref={keyId} sse=aws:kms head_key_match=true " +
            $"sha256_match=true raw_scan_files={encryptedScanned} raw_plain_marker_found=false");
    }

    [Fact]
    public async Task TcSto004_related_plaintext_object_without_sse_kms_is_rejected_without_returning_bytes()
    {
        var keyId = Environment.GetEnvironmentVariable("CLOUDVNA_S3_TEST_KMS_KEY_ID") is { Length: > 0 } value
            ? value
            : "alias/cvna-contract";
        var dataDir = Environment.GetEnvironmentVariable("CLOUDVNA_S3_TEST_MINIO_DATA_DIR") is { Length: > 0 } dir
            ? dir
            : throw new InvalidOperationException("缺少 CLOUDVNA_S3_TEST_MINIO_DATA_DIR；请通过 scripts/storage/run-s3-provider-contract-tests.sh 运行。");
        var profile = CreateProfile(fixture.Endpoint, fixture.Bucket, keyId, "s02-minio-reject-profile");
        await using var provider = _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));
        var service = new SseKmsStorageService(profile, provider);
        var marker = $"T05S02_PLAIN_MARKER_{Guid.NewGuid():N}";
        var payload = Encoding.UTF8.GetBytes($"{marker}:plaintext-control");
        var key = $"s02/plain-{Guid.NewGuid():N}.dcm";

        // Positive control: direct provider Put without SSE-KMS writes plaintext; raw data scan must detect it.
        await provider.PutAsync(new S3PutRequest(key, new MemoryStream(payload), payload.Length, "application/dicom"));
        var (scanned, found) = await ScanDataDirectoryAsync(dataDir, marker);
        Assert.True(scanned > 0);
        Assert.True(found, "Positive control failed: plaintext marker was not detected on disk.");

        var headException = await Assert.ThrowsAsync<StorageKmsException>(() => service.HeadAsync(key));
        Assert.Equal(StorageKmsErrorCodes.SseNotApplied, headException.ErrorCode);
        var openException = await Assert.ThrowsAsync<StorageKmsException>(() => service.OpenAsync(key));
        Assert.Equal(StorageKmsErrorCodes.SseNotApplied, openException.ErrorCode);
        Assert.False(openException.Retryable);
        output.WriteLine(
            $"T05S02_PLAINTEXT_REJECTED=PASS control_scan_files={scanned} control_plain_marker_found=true " +
            $"head_error={headException.ErrorCode} open_error={openException.ErrorCode} bytes_returned=0");
    }

    [Fact]
    public async Task Multipart_upload_applies_sse_kms_and_roundtrips()
    {
        var keyId = Environment.GetEnvironmentVariable("CLOUDVNA_S3_TEST_KMS_KEY_ID") is { Length: > 0 } value
            ? value
            : "alias/cvna-contract";
        var profile = CreateProfile(fixture.Endpoint, fixture.Bucket, keyId, "s02-minio-multipart-profile");
        await using var provider = _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));
        var service = new SseKmsStorageService(profile, provider);
        var payload = new byte[S3MultipartConstraints.MinPartSizeBytes];
        Random.Shared.NextBytes(payload);
        var expectedSha256 = Convert.ToHexString(SHA256.HashData(payload));
        var key = $"s02/multipart-{Guid.NewGuid():N}.dcm";

        var put = await service.PutMultipartAsync(new S3MultipartPutRequest(
            key,
            new MemoryStream(payload),
            S3MultipartConstraints.MinPartSizeBytes,
            "application/dicom"));

        var head = await service.HeadAsync(key, put.VersionId);
        Assert.NotNull(head);
        Assert.Equal("aws:kms", head!.ServerSideEncryption);
        Assert.True(IsSameKeyMetadata(head.KmsKeyId, keyId), $"unexpected KmsKeyId metadata: {head.KmsKeyId}");
        Assert.Equal(payload.Length, head.ContentLength);
        await using var content = await service.OpenAsync(key, put.VersionId);
        Assert.NotNull(content);
        using var buffer = new MemoryStream();
        await content!.Content.CopyToAsync(buffer);
        Assert.Equal(payload.Length, buffer.Length);
        Assert.Equal(expectedSha256, Convert.ToHexString(SHA256.HashData(buffer.ToArray())));
        output.WriteLine(
            $"T05S02_SSE_KMS_MULTIPART=PASS bytes={payload.Length} sse=aws:kms key_ref={keyId} sha256_match=true");
    }

    private static StorageProfile CreateProfile(string endpoint, string bucket, string keyId, string name) =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            name,
            StorageProviderType.S3,
            endpoint,
            "us-east-1",
            bucket,
            "tenant/s02/",
            "env://CLOUDVNA_S3_TEST_SECRET_REF",
            StorageEncryptionMode.SseKms,
            keyId,
            true,
            true,
            true,
            StorageLifecycleClass.Standard);

    private static bool IsSameKeyMetadata(string? actual, string expected) =>
        string.Equals(actual, expected, StringComparison.Ordinal)
        || string.Equals(actual, "arn:aws:kms:" + expected, StringComparison.Ordinal);

    private static async Task<(int Scanned, bool Found)> ScanDataDirectoryAsync(string dataDir, string marker)
    {
        var markerBytes = Encoding.ASCII.GetBytes(marker);
        var scanned = 0;
        foreach (var file in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
        {
            scanned++;
            var bytes = await File.ReadAllBytesAsync(file);
            if (ContainsBytes(bytes, markerBytes))
            {
                return (scanned, true);
            }
        }

        return (scanned, false);
    }

    private static bool ContainsBytes(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>CVNA-M1-T05-S02：SSE-KMS 请求字段注入与 KMS 权限/密钥错误映射的确定性故障注入契约测试。</summary>
[Trait("Requirement", "CVNA-M1-T05-S02")]
public sealed class SseKmsErrorMappingContractTests(ITestOutputHelper output)
{
    private const string TestAccessKey = "AKIA_S02_TEST_ACCESS_KEY";
    private const string TestSecretKey = "S02_TEST_SECRET_KEY_NOT_LEAKED";
    private const string KmsKeyId = "alias/contract-test";
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task Put_injects_sse_kms_headers_and_maps_kms_access_denied_without_retry()
    {
        await using var server = new FaultInjectingS3Server((_, _) => new FaultResponse(
            403,
            ErrorCode: "AccessDenied",
            ErrorMessage: "User is not authorized to perform: kms:GenerateDataKey on resource"));
        await using var provider = CreateProvider(server.Endpoint);
        var service = new SseKmsStorageService(CreateProfile(server.Endpoint), provider);
        var payload = Encoding.UTF8.GetBytes("sse-kms-denied");

        var exception = await Assert.ThrowsAsync<StorageKmsException>(() =>
            service.PutAsync(new S3PutRequest("objects/denied", new MemoryStream(payload), payload.Length)));

        Assert.Equal(StorageKmsErrorCodes.PermissionDenied, exception.ErrorCode);
        Assert.Equal(StorageKmsErrorCategory.PermissionDenied, exception.Category);
        Assert.False(exception.Retryable);
        Assert.Equal(1, server.RequestCount);
        var headers = Assert.Single(server.CapturedHeaders);
        Assert.Equal("aws:kms", headers["x-amz-server-side-encryption"]);
        Assert.Equal(KmsKeyId, headers["x-amz-server-side-encryption-aws-kms-key-id"]);
        Assert.DoesNotContain(TestAccessKey, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(TestSecretKey, exception.ToString(), StringComparison.Ordinal);
        output.WriteLine(
            $"T05S02_PUT_SSE_KMS_HEADERS=PASS sse=aws:kms key_ref={KmsKeyId} " +
            $"error={exception.ErrorCode} server_requests={server.RequestCount} retryable=false");
    }

    [Theory]
    [InlineData(400, "KMS.AccessDeniedException", null, StorageKmsErrorCodes.PermissionDenied)]
    [InlineData(403, "AccessDenied", "User is not authorized to perform: kms:Decrypt on resource", StorageKmsErrorCodes.PermissionDenied)]
    [InlineData(400, "KMS.NotFoundException", null, StorageKmsErrorCodes.KeyNotFound)]
    [InlineData(400, "KMS.DisabledException", null, StorageKmsErrorCodes.KeyUnavailable)]
    [InlineData(400, "KMS.InvalidKeyUsageException", null, StorageKmsErrorCodes.KeyInvalid)]
    public async Task Kms_error_codes_map_to_typed_fail_closed_exceptions_without_retry(
        int status,
        string errorCode,
        string? errorMessage,
        string expectedCode)
    {
        await using var server = new FaultInjectingS3Server((_, _) => new FaultResponse(status, ErrorCode: errorCode, ErrorMessage: errorMessage));
        await using var provider = CreateProvider(server.Endpoint);
        var service = new SseKmsStorageService(CreateProfile(server.Endpoint), provider);

        var exception = await Assert.ThrowsAsync<StorageKmsException>(() => service.OpenAsync("objects/denied"));

        Assert.Equal(expectedCode, exception.ErrorCode);
        Assert.Equal("GetObject", exception.Operation);
        Assert.Equal(errorCode, exception.DetailCode);
        Assert.False(exception.Retryable);
        Assert.Equal(1, server.RequestCount);
        Assert.IsType<S3ProviderException>(exception.InnerException);
        Assert.DoesNotContain(TestSecretKey, exception.ToString(), StringComparison.Ordinal);
        output.WriteLine(
            $"T05S02_KMS_ERROR_MAP=PASS status={status} s3_code={errorCode} mapped={exception.ErrorCode} " +
            $"category={exception.Category} server_requests={server.RequestCount} retryable=false");
    }

    private static StorageProfile CreateProfile(string endpoint) =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "s02-fault-profile",
            StorageProviderType.S3,
            endpoint,
            "us-east-1",
            "fault-bucket",
            "tenant/s02/",
            "env://CLOUDVNA_S3_TEST_SECRET_REF",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            true,
            true,
            true,
            StorageLifecycleClass.Standard);

    private IS3Provider CreateProvider(string endpoint) =>
        _factory.Create(
            CreateProfile(endpoint),
            new S3ProviderCredentials(TestAccessKey, TestSecretKey),
            new S3ProviderOptions(
                maxRetries: 2,
                operationTimeout: TimeSpan.FromSeconds(2),
                retryBaseDelay: TimeSpan.FromMilliseconds(10)));
}
