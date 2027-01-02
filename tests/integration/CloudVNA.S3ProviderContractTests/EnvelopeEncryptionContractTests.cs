using System.Security.Cryptography;
using System.Text;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>
/// CVNA-M1-T05-S04：MinIO 等价环境下 EnvelopeAesGcm 端到端兼容/负向验证：
/// 密文落盘无明文、跨对象搬运与篡改 100% 拒绝且不返回任何明文。
/// </summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T05-S04")]
public sealed class EnvelopeEncryptionContractTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string LocalKekRef = "local-kek://cvna-contract-s04";
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task Envelope_aes_gcm_roundtrips_through_minio_without_plaintext_on_disk_and_rejects_move_or_tamper()
    {
        var dataDir = Environment.GetEnvironmentVariable("CLOUDVNA_S3_TEST_MINIO_DATA_DIR") is { Length: > 0 } dir
            ? dir
            : throw new InvalidOperationException("缺少 CLOUDVNA_S3_TEST_MINIO_DATA_DIR；请通过 scripts/storage/run-s3-provider-contract-tests.sh 运行。");
        var profile = CreateProfile(fixture.Endpoint, fixture.Bucket);
        var keyReference = StorageEncryptionKeyResolver.Resolve(profile);
        Assert.Equal(StorageEncryptionMode.EnvelopeAesGcm, keyReference.Mode);
        Assert.Equal(StorageEncryptionKeyKind.LocalKek, keyReference.Kind);

        await using var provider = _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));
        var kms = new ContractKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(kms);
        var objectId = Guid.NewGuid();
        var aad = new ObjectEncryptionAad(TenantId, profile.Id, objectId);
        var marker = $"T05S04_ENC_MARKER_{Guid.NewGuid():N}";
        var payload = Encoding.UTF8.GetBytes($"{marker}:{new string('E', 4096)}");

        using var plaintext = new MemoryStream(payload);
        using var ciphertext = new MemoryStream();
        var metadata = await encryptor.EncryptAsync(plaintext, ciphertext, aad, keyReference);
        var blob = ciphertext.ToArray();
        var dek = kms.LastPlaintextKeySnapshot;
        Assert.Equal(keyReference.KeyId, metadata.KeyId);
        Assert.Equal(StorageObject.EnvelopeAesGcmAlgVersion, metadata.AlgorithmVersion);
        Assert.Equal(-1, blob.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker)));
        Assert.Equal(-1, blob.AsSpan().IndexOf(dek));

        var storageObject = StorageObject.Create(
            profile, objectId, "v1", blob.Length, Convert.ToHexString(SHA256.HashData(blob)).ToLowerInvariant(),
            "etag-s04", StorageEncryptionMode.EnvelopeAesGcm, metadata.KeyId, metadata.AlgorithmVersion,
            metadata.Nonce, metadata.Tag, DateTimeOffset.UtcNow);
        var key = $"s04/{Guid.NewGuid():N}.bin";
        var put = await provider.PutAsync(new S3PutRequest(
            key, new MemoryStream(blob), blob.Length, "application/octet-stream",
            new Dictionary<string, string> { ["cvna-requirement"] = "CVNA-M1-T05-S04" }));

        var head = await provider.HeadAsync(key, put.VersionId);
        Assert.NotNull(head);
        Assert.Equal(blob.Length, head!.ContentLength);
        Assert.Equal("CVNA-M1-T05-S04", head.Metadata["cvna-requirement"]);
        Assert.Equal(storageObject.ByteSize, head.ContentLength);

        var (encryptedScanned, encryptedFound) = await ScanDataDirectoryAsync(dataDir, marker);
        Assert.True(encryptedScanned > 0, "MinIO data directory should contain persisted files.");
        Assert.False(encryptedFound, "Envelope ciphertext must not contain the plaintext payload on disk.");

        var controlMarker = $"T05S04_CONTROL_MARKER_{Guid.NewGuid():N}";
        var controlPayload = Encoding.UTF8.GetBytes(controlMarker);
        var controlKey = $"s04/control-{Guid.NewGuid():N}.txt";
        await provider.PutAsync(new S3PutRequest(controlKey, new MemoryStream(controlPayload), controlPayload.Length, "text/plain"));
        var (controlScanned, controlFound) = await ScanDataDirectoryAsync(dataDir, controlMarker);
        Assert.True(controlScanned > 0);
        Assert.True(controlFound, "Positive control failed: plaintext marker was not detected on disk.");

        byte[] storedCiphertext;
        await using (var content = await provider.GetAsync(key, put.VersionId))
        {
            Assert.NotNull(content);
            using var buffer = new MemoryStream();
            await content!.Content.CopyToAsync(buffer);
            storedCiphertext = buffer.ToArray();
        }

        Assert.Equal(blob, storedCiphertext);
        using (var input = new MemoryStream(storedCiphertext))
        using (var decrypted = new MemoryStream())
        {
            await encryptor.DecryptAsync(input, decrypted, metadata, aad, keyReference);
            Assert.Equal(payload, decrypted.ToArray());
        }

        var crossObjectAad = new ObjectEncryptionAad(TenantId, profile.Id, Guid.NewGuid());
        using (var input = new MemoryStream(storedCiphertext))
        using (var leaked = new MemoryStream())
        {
            await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
                () => encryptor.DecryptAsync(input, leaked, metadata, crossObjectAad, keyReference));
            Assert.Equal(0, leaked.Length);
        }

        var tampered = (byte[])storedCiphertext.Clone();
        tampered[^1] ^= 0x01;
        using (var input = new MemoryStream(tampered))
        using (var leaked = new MemoryStream())
        {
            await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
                () => encryptor.DecryptAsync(input, leaked, metadata, aad, keyReference));
            Assert.Equal(0, leaked.Length);
        }

        Assert.Equal(-1, storedCiphertext.AsSpan().IndexOf(dek));
        Assert.All(kms.IssuedKeys, value => Assert.All(value, b => Assert.Equal((byte)0, b)));
        output.WriteLine(
            $"T05S04_ENVELOPE_MINIO_COMPAT=PASS bytes={payload.Length} ciphertext_bytes={storedCiphertext.Length} " +
            $"raw_scan_files={encryptedScanned} raw_plain_marker_found=false control_detect=true " +
            "cross_object_rejected=true tampered_rejected=true plaintext_on_failure=0");
    }

    private static StorageProfile CreateProfile(string endpoint, string bucket) => StorageProfile.Create(
        TenantId, Guid.NewGuid(), "s04-minio-envelope-profile", StorageProviderType.S3,
        endpoint, "us-east-1", bucket,
        "tenant/s04-contract/", "env://CLOUDVNA_S3_TEST_SECRET_REF",
        StorageEncryptionMode.EnvelopeAesGcm, LocalKekRef,
        true, true, true, StorageLifecycleClass.Standard);

    private static async Task<(int Scanned, bool Found)> ScanDataDirectoryAsync(string dataDir, string marker)
    {
        var markerBytes = Encoding.ASCII.GetBytes(marker);
        var scanned = 0;
        foreach (var file in Directory.EnumerateFiles(dataDir, "*", SearchOption.AllDirectories))
        {
            scanned++;
            var bytes = await File.ReadAllBytesAsync(file);
            if (ContainsBytes(bytes, markerBytes)) return (scanned, true);
        }

        return (scanned, false);
    }

    private static bool ContainsBytes(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.AsSpan(i, needle.Length).SequenceEqual(needle)) return true;
        }

        return false;
    }

    private sealed class ContractKmsProvider : IKmsProvider
    {
        private readonly byte[] _dek = Enumerable.Range(0, KmsDataKey.PlaintextKeyBytes)
            .Select(index => (byte)(0x3C + index * 5)).ToArray();
        private readonly List<byte[]> _issuedKeys = [];

        public byte[] LastPlaintextKeySnapshot { get; private set; } = [];
        public IReadOnlyList<byte[]> IssuedKeys => _issuedKeys;

        public Task<KmsKeyDescriptor> DescribeKeyAsync(
            StorageEncryptionKeyReference keyReference, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new KmsKeyDescriptor(keyReference.KeyId, "v1"));
        }

        public Task<KmsDataKey> GenerateDataKeyAsync(
            StorageEncryptionKeyReference keyReference, ObjectEncryptionAad aad,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LastPlaintextKeySnapshot = _dek.ToArray();
            var issued = _dek.ToArray();
            _issuedKeys.Add(issued);
            var wrapped = Wrap(keyReference.KeyId, issued, aad.ToCanonicalBytes());
            return Task.FromResult(new KmsDataKey(
                issued, new KmsDataKeyEnvelope(Convert.ToBase64String(wrapped), keyReference.KeyId, "v1")));
        }

        public Task<byte[]> DecryptDataKeyAsync(
            StorageEncryptionKeyReference keyReference, KmsDataKeyEnvelope envelope,
            ObjectEncryptionAad aad, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return Task.FromResult(Unwrap(
                    keyReference.KeyId, Convert.FromBase64String(envelope.WrappedKey), aad.ToCanonicalBytes()));
            }
            catch (CryptographicException exception)
            {
                return Task.FromException<byte[]>(exception);
            }
        }

        private static byte[] Wrap(string keyId, byte[] plaintext, byte[] context)
        {
            const int nonceLength = 12;
            const int tagLength = 16;
            var wrapped = new byte[nonceLength + plaintext.Length + tagLength];
            var nonce = wrapped.AsSpan(0, nonceLength);
            var ciphertext = wrapped.AsSpan(nonceLength, plaintext.Length);
            var tag = wrapped.AsSpan(nonceLength + plaintext.Length, tagLength);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(DeriveKek(keyId), tagLength);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, context);
            return wrapped;
        }

        private static byte[] Unwrap(string keyId, byte[] wrapped, byte[] context)
        {
            const int nonceLength = 12;
            const int tagLength = 16;
            if (wrapped.Length != nonceLength + KmsDataKey.PlaintextKeyBytes + tagLength)
            {
                throw new CryptographicException("封装数据密钥长度非法。");
            }

            var plaintext = new byte[KmsDataKey.PlaintextKeyBytes];
            using var aes = new AesGcm(DeriveKek(keyId), tagLength);
            aes.Decrypt(
                wrapped.AsSpan(0, nonceLength),
                wrapped.AsSpan(nonceLength, KmsDataKey.PlaintextKeyBytes),
                wrapped.AsSpan(nonceLength + KmsDataKey.PlaintextKeyBytes, tagLength),
                plaintext,
                context);
            return plaintext;
        }

        private static byte[] DeriveKek(string keyId) =>
            SHA256.HashData(Encoding.UTF8.GetBytes($"cvna-s04-contract-kek|{keyId}"));
    }
}
