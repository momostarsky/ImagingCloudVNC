using System.Text;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T05-S02：SSE-KMS 上传/读取路径、元数据 fail-closed 与 KMS 权限错误映射单元测试（TC-STO-004/012 相关）。</summary>
[Trait("Requirement", "CVNA-M1-T05-S02")]
public sealed class SseKmsStorageServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string KmsKeyId = "alias/contract-test";

    [Fact]
    public void Constructor_resolves_sse_kms_profile_and_rejects_non_sse_modes()
    {
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), new FakeS3Provider());

        Assert.Equal(StorageEncryptionMode.SseKms, service.KeyReference.Mode);
        Assert.Equal(KmsKeyId, service.KeyReference.KeyId);

        var mismatch = Assert.Throws<StorageEncryptionConfigurationException>(() =>
            new SseKmsStorageService(CreateProfile(StorageEncryptionMode.EnvelopeAesGcm, "local-kek://test"), new FakeS3Provider()));
        Assert.Equal(StorageEncryptionConfigurationException.KeyModeMismatch, mismatch.ErrorCode);

        Assert.Throws<ArgumentNullException>(() =>
            new SseKmsStorageService(null!, new FakeS3Provider()));
        Assert.Throws<ArgumentNullException>(() =>
            new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), null!));
    }

    [Fact]
    public async Task Put_injects_sse_kms_key_and_verifies_head_metadata()
    {
        var provider = new FakeS3Provider { HeadResult = EncryptedInfo(KmsKeyId) };
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);

        var result = await service.PutAsync(new S3PutRequest("objects/a", new MemoryStream([1, 2, 3]), 3));

        Assert.Equal(KmsKeyId, provider.LastPutRequest!.SseKmsKeyId);
        Assert.Equal(1, provider.HeadCalls);
        Assert.Equal("version-1", provider.LastHeadVersionId);
        Assert.Equal("version-1", result.VersionId);
    }

    [Theory]
    [InlineData(null, null, StorageKmsErrorCodes.SseNotApplied)]
    [InlineData("AES256", KmsKeyId, StorageKmsErrorCodes.SseNotApplied)]
    [InlineData("aws:kms", "alias/other-key", StorageKmsErrorCodes.KeyMismatch)]
    public async Task Put_fails_closed_when_sse_kms_not_applied_or_key_mismatch(
        string? sseMethod,
        string? keyId,
        string expectedCode)
    {
        var provider = new FakeS3Provider { HeadResult = EncryptedInfo(keyId, sseMethod) };
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);

        var exception = await Assert.ThrowsAsync<StorageKmsException>(() =>
            service.PutAsync(new S3PutRequest("objects/a", new MemoryStream([1, 2, 3]), 3)));

        Assert.Equal(expectedCode, exception.ErrorCode);
        Assert.False(exception.Retryable);
        Assert.Equal(1, provider.PutCalls);
        Assert.Equal(1, provider.HeadCalls);
    }

    [Fact]
    public async Task Put_rejects_request_with_conflicting_key_before_provider_call()
    {
        var provider = new FakeS3Provider();
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);
        var request = new S3PutRequest(
            "objects/a", new MemoryStream([1]), 1, "application/octet-stream", null, null, "alias/conflict");

        var exception = await Assert.ThrowsAsync<StorageEncryptionConfigurationException>(() => service.PutAsync(request));

        Assert.Equal(StorageEncryptionConfigurationException.KeyModeMismatch, exception.ErrorCode);
        Assert.Equal(0, provider.PutCalls);
        Assert.Equal(0, provider.HeadCalls);
    }

    [Fact]
    public async Task Multipart_put_injects_sse_kms_key_and_verifies_head_metadata()
    {
        var provider = new FakeS3Provider { HeadResult = EncryptedInfo(KmsKeyId) };
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);
        var request = new S3MultipartPutRequest(
            "objects/multipart", new MemoryStream([1, 2, 3]), S3MultipartConstraints.MinPartSizeBytes);

        var result = await service.PutMultipartAsync(request);

        Assert.Equal(KmsKeyId, provider.LastMultipartRequest!.SseKmsKeyId);
        Assert.Equal(1, provider.HeadCalls);
        Assert.Equal("version-1", result.VersionId);
    }

    [Fact]
    public async Task Head_verifies_sse_kms_metadata_and_returns_info()
    {
        var provider = new FakeS3Provider { HeadResult = EncryptedInfo(KmsKeyId) };
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);

        var info = await service.HeadAsync("objects/a", "version-9");

        Assert.NotNull(info);
        Assert.Equal("aws:kms", info!.ServerSideEncryption);
        Assert.Equal(KmsKeyId, info.KmsKeyId);
        Assert.Equal("version-9", provider.LastHeadVersionId);

        provider.HeadResult = null;
        Assert.Null(await service.HeadAsync("objects/missing"));

        provider.HeadResult = EncryptedInfo("alias/other-key");
        var exception = await Assert.ThrowsAsync<StorageKmsException>(() => service.HeadAsync("objects/a"));
        Assert.Equal(StorageKmsErrorCodes.KeyMismatch, exception.ErrorCode);
    }

    [Fact]
    public async Task Open_returns_stream_when_metadata_matches_and_disposes_on_mismatch()
    {
        var provider = new FakeS3Provider();
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);
        var payload = Encoding.UTF8.GetBytes("SSE-KMS decrypted stream");
        var disposed = false;
        provider.GetResult = new S3ObjectContent(
            EncryptedInfo(KmsKeyId),
            new MemoryStream(payload),
            () =>
            {
                disposed = true;
                return ValueTask.CompletedTask;
            });

        await using (var content = await service.OpenAsync("objects/a"))
        {
            Assert.NotNull(content);
            using var reader = new StreamReader(content!.Content);
            Assert.Equal("SSE-KMS decrypted stream", await reader.ReadToEndAsync());
        }

        Assert.True(disposed);

        var rejectedDisposed = false;
        provider.GetResult = new S3ObjectContent(
            EncryptedInfo("alias/other-key"),
            new MemoryStream(payload),
            () =>
            {
                rejectedDisposed = true;
                return ValueTask.CompletedTask;
            });

        var exception = await Assert.ThrowsAsync<StorageKmsException>(() => service.OpenAsync("objects/a"));
        Assert.Equal(StorageKmsErrorCodes.KeyMismatch, exception.ErrorCode);
        Assert.True(rejectedDisposed);
    }

    [Theory]
    [InlineData(S3ErrorCategory.KmsAccessDenied, "KMS.AccessDeniedException", 400, StorageKmsErrorCodes.PermissionDenied, StorageKmsErrorCategory.PermissionDenied)]
    [InlineData(S3ErrorCategory.KmsKeyNotFound, "KMS.NotFoundException", 400, StorageKmsErrorCodes.KeyNotFound, StorageKmsErrorCategory.KeyNotFound)]
    [InlineData(S3ErrorCategory.KmsKeyUnavailable, "KMS.DisabledException", 400, StorageKmsErrorCodes.KeyUnavailable, StorageKmsErrorCategory.KeyUnavailable)]
    [InlineData(S3ErrorCategory.KmsKeyInvalid, "KMS.InvalidKeyUsageException", 400, StorageKmsErrorCodes.KeyInvalid, StorageKmsErrorCategory.KeyInvalid)]
    public async Task Kms_provider_errors_map_to_typed_fail_closed_exceptions(
        S3ErrorCategory providerCategory,
        string providerCode,
        int status,
        string expectedCode,
        StorageKmsErrorCategory expectedCategory)
    {
        var providerError = new S3ProviderException("PutObject", providerCategory, false, 1, status, providerCode);
        var provider = new FakeS3Provider { PutException = providerError };
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);

        var exception = await Assert.ThrowsAsync<StorageKmsException>(() =>
            service.PutAsync(new S3PutRequest("objects/a", new MemoryStream([1]), 1)));

        Assert.Equal(expectedCode, exception.ErrorCode);
        Assert.Equal(expectedCategory, exception.Category);
        Assert.Equal("PutObject", exception.Operation);
        Assert.Equal(providerCode, exception.DetailCode);
        Assert.False(exception.Retryable);
        Assert.Same(providerError, exception.InnerException);
        Assert.DoesNotContain("SecretKey", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, provider.PutCalls);
        Assert.Equal(0, provider.HeadCalls);
    }

    [Fact]
    public async Task Raw_kms_error_code_maps_even_when_provider_category_is_generic_and_non_kms_passes_through()
    {
        var provider = new FakeS3Provider
        {
            PutException = new S3ProviderException("PutObject", S3ErrorCategory.AccessDenied, false, 1, 403, "KMS.AccessDeniedException"),
        };
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);

        var kms = await Assert.ThrowsAsync<StorageKmsException>(() =>
            service.PutAsync(new S3PutRequest("objects/a", new MemoryStream([1]), 1)));
        Assert.Equal(StorageKmsErrorCodes.PermissionDenied, kms.ErrorCode);

        var conflict = new S3ProviderException("PutObject", S3ErrorCategory.Conflict, false, 1, 412, "PreconditionFailed");
        provider.PutException = conflict;
        var passthrough = await Assert.ThrowsAsync<S3ProviderException>(() =>
            service.PutAsync(new S3PutRequest("objects/a", new MemoryStream([1]), 1)));
        Assert.Same(conflict, passthrough);
        Assert.Equal(S3ErrorCategory.Conflict, passthrough.Category);
    }

    [Fact]
    public async Task Key_unavailable_read_rejects_before_returning_stream()
    {
        var provider = new FakeS3Provider
        {
            GetException = new S3ProviderException("GetObject", S3ErrorCategory.KmsKeyUnavailable, false, 1, 400, "KMS.DisabledException"),
        };
        var service = new SseKmsStorageService(CreateProfile(StorageEncryptionMode.SseKms, KmsKeyId), provider);

        var exception = await Assert.ThrowsAsync<StorageKmsException>(() => service.OpenAsync("objects/a"));

        Assert.Equal(StorageKmsErrorCodes.KeyUnavailable, exception.ErrorCode);
        Assert.Equal(1, provider.GetCalls);
    }

    private static StorageProfile CreateProfile(StorageEncryptionMode mode, string keyRef) =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "sse-kms-test-profile",
            StorageProviderType.S3,
            "https://s3.local.example",
            "us-east-1",
            "cvna-test-bucket",
            "hospital-a/",
            "env://CLOUDVNA_TEST_SECRET_REF",
            mode,
            keyRef,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);

    private static S3ObjectInfo EncryptedInfo(string? keyId, string? method = "aws:kms") =>
        new(
            "hospital-a/objects/a",
            3,
            "etag",
            "application/octet-stream",
            "version-1",
            new Dictionary<string, string>(),
            method,
            keyId);

    private sealed class FakeS3Provider : IS3Provider
    {
        public string BucketName => "cvna-test-bucket";
        public int PutCalls { get; private set; }
        public int HeadCalls { get; private set; }
        public int GetCalls { get; private set; }
        public S3PutRequest? LastPutRequest { get; private set; }
        public S3MultipartPutRequest? LastMultipartRequest { get; private set; }
        public string? LastHeadVersionId { get; private set; }
        public S3PutResult? PutResult { get; set; }
        public S3ObjectInfo? HeadResult { get; set; }
        public S3ObjectContent? GetResult { get; set; }
        public Exception? PutException { get; set; }
        public Exception? GetException { get; set; }

        public Task<S3PutResult> PutAsync(S3PutRequest request, CancellationToken cancellationToken = default)
        {
            PutCalls++;
            LastPutRequest = request;
            if (PutException is not null) throw PutException;
            return Task.FromResult(PutResult ?? new S3PutResult(request.ObjectKey, request.ContentLength, "etag", "version-1"));
        }

        public Task<S3PutResult> PutMultipartAsync(S3MultipartPutRequest request, CancellationToken cancellationToken = default)
        {
            LastMultipartRequest = request;
            return Task.FromResult(PutResult ?? new S3PutResult(request.ObjectKey, 0, "etag-mp", "version-1"));
        }

        public Task<S3ObjectInfo?> HeadAsync(string objectKey, string? versionId = null, CancellationToken cancellationToken = default)
        {
            HeadCalls++;
            LastHeadVersionId = versionId;
            return Task.FromResult(HeadResult);
        }

        public Task<S3ObjectContent?> GetAsync(string objectKey, string? versionId = null, CancellationToken cancellationToken = default)
        {
            GetCalls++;
            if (GetException is not null) throw GetException;
            return Task.FromResult(GetResult);
        }

        public Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<S3MultipartUpload> InitiateMultipartUploadAsync(S3MultipartInitiateRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3UploadedPart> UploadPartAsync(S3UploadPartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3PutResult> CompleteMultipartUploadAsync(S3CompleteMultipartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task AbortMultipartUploadAsync(string objectKey, string uploadId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
