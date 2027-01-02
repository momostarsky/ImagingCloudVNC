using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T05-S04：加密负向/兼容验证与“无明文密钥落库或进日志”证据测试。</summary>
[Trait("Requirement", "CVNA-M1-T05-S04")]
public sealed class EncryptionVerificationEvidenceTests(ITestOutputHelper output)
{
    private const string PlainMarker = "PHI-PLAINTEXT-MARKER-CVNA-S04";
    private const string KmsKeyArn = "arn:aws:kms:ap-southeast-1:123456789012:key/55555555-6666-7777-8888-999999999999";
    private const string LocalKekRef = "local-kek://cvna-s04-compat";
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ObjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public void Encryption_modes_are_isolated_and_plaintext_key_material_is_rejected_everywhere()
    {
        var envelopeReference = StorageEncryptionKeyResolver.Parse(
            StorageEncryptionMode.EnvelopeAesGcm, LocalKekRef);
        Assert.Equal(StorageEncryptionMode.EnvelopeAesGcm, envelopeReference.Mode);
        Assert.Equal(StorageEncryptionKeyKind.LocalKek, envelopeReference.Kind);

        var sseReference = StorageEncryptionKeyResolver.Parse(StorageEncryptionMode.SseKms, KmsKeyArn);
        Assert.Equal(StorageEncryptionMode.SseKms, sseReference.Mode);
        Assert.Equal(StorageEncryptionKeyKind.AwsKmsKey, sseReference.Kind);

        var sseWithLocalKek = Assert.Throws<StorageEncryptionConfigurationException>(
            () => StorageEncryptionKeyResolver.Parse(StorageEncryptionMode.SseKms, LocalKekRef));
        Assert.Equal(StorageEncryptionConfigurationException.KeyModeMismatch, sseWithLocalKek.ErrorCode);

        var missingKey = Assert.Throws<StorageEncryptionConfigurationException>(
            () => StorageEncryptionKeyResolver.Parse(StorageEncryptionMode.EnvelopeAesGcm, " "));
        Assert.Equal(StorageEncryptionConfigurationException.KeyNotConfigured, missingKey.ErrorCode);

        var rawKeyMaterial = Convert.ToBase64String(Encoding.UTF8.GetBytes(new string('K', 32)));
        var rawProfileKey = Assert.Throws<ArgumentException>(() => StorageProfile.Create(
            TenantId, Guid.NewGuid(), "raw-key-profile", StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-s04-bucket", "tenant/s04/",
            "vault://kv/cvna/s3", StorageEncryptionMode.EnvelopeAesGcm, rawKeyMaterial,
            true, true, true, StorageLifecycleClass.Standard));
        Assert.Contains("encryptionKeyRef", rawProfileKey.ParamName!, StringComparison.Ordinal);

        var profile = CreateEnvelopeProfile();
        var rawObjectKey = Assert.Throws<ArgumentException>(() => StorageObject.Create(
            profile, ObjectId, "v1", 16, new string('a', 64), "etag-s04",
            StorageEncryptionMode.EnvelopeAesGcm, rawKeyMaterial, StorageObject.EnvelopeAesGcmAlgVersion,
            Convert.ToBase64String(new byte[StorageObject.EnvelopeNonceByteLength]),
            Convert.ToBase64String(new byte[StorageObject.EnvelopeTagByteLength]), DateTimeOffset.UtcNow));
        Assert.Equal("encryptionKeyId", rawObjectKey.ParamName);

        var missingEnvelopeFields = Assert.Throws<ArgumentException>(() => StorageObject.Create(
            profile, ObjectId, "v1", 16, new string('a', 64), "etag-s04",
            StorageEncryptionMode.EnvelopeAesGcm, KmsKeyArn, StorageObject.EnvelopeAesGcmAlgVersion,
            null, null, DateTimeOffset.UtcNow));
        Assert.Equal("nonce", missingEnvelopeFields.ParamName);

        var sseWithEnvelopeFields = Assert.Throws<ArgumentException>(() => StorageObject.Create(
            profile, ObjectId, "v1", 16, new string('a', 64), "etag-s04",
            StorageEncryptionMode.SseKms, KmsKeyArn, StorageObject.EnvelopeAesGcmAlgVersion,
            Convert.ToBase64String(new byte[StorageObject.EnvelopeNonceByteLength]),
            Convert.ToBase64String(new byte[StorageObject.EnvelopeTagByteLength]), DateTimeOffset.UtcNow));
        Assert.Equal("nonce", sseWithEnvelopeFields.ParamName);

        output.WriteLine(
            "T05S04_MODE_ISOLATION=PASS sse_local_kek_mismatch=true missing_key_rejected=true " +
            "raw_profile_key_rejected=true raw_object_key_rejected=true envelope_fields_enforced=true");
    }

    [Fact]
    public async Task Envelope_encryption_metadata_outputs_and_diagnostics_never_expose_plaintext_dek_or_payload()
    {
        var profile = CreateEnvelopeProfile();
        var keyReference = StorageEncryptionKeyResolver.Resolve(profile);
        var kms = new RotatingTestKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(kms);
        var aad = new ObjectEncryptionAad(TenantId, profile.Id, ObjectId);
        var payload = Encoding.UTF8.GetBytes($"{PlainMarker}|{new string('P', 96)}|tail");

        var originalOut = Console.Out;
        var captured = new StringWriter();
        Console.SetOut(captured);
        EnvelopeEncryptionMetadata metadata;
        byte[] blob;
        try
        {
            using var plaintext = new MemoryStream(payload);
            using var ciphertext = new MemoryStream();
            metadata = await encryptor.EncryptAsync(plaintext, ciphertext, aad, keyReference);
            blob = ciphertext.ToArray();

            using var input = new MemoryStream(blob);
            using var decrypted = new MemoryStream();
            await encryptor.DecryptAsync(input, decrypted, metadata, aad, keyReference);
            Assert.Equal(payload, decrypted.ToArray());
            output.WriteLine(
                $"T05S04_PLAINTEXT_KEY_LEAK=PASS bytes={payload.Length} ciphertext_bytes={blob.Length} " +
                "metadata_only_refs=true logs_checked=true");
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        var dek = kms.LastPlaintextKeySnapshot;
        var dekBase64 = Convert.ToBase64String(dek);
        var dekHex = Convert.ToHexString(dek).ToLowerInvariant();
        Assert.Equal(KmsDataKey.PlaintextKeyBytes, dek.Length);
        Assert.DoesNotContain(PlainMarker, captured.ToString(), StringComparison.Ordinal);

        var storageObject = StorageObject.Create(
            profile, ObjectId, "v1", blob.Length, Convert.ToHexString(SHA256.HashData(blob)).ToLowerInvariant(),
            "etag-s04", StorageEncryptionMode.EnvelopeAesGcm, metadata.KeyId, metadata.AlgorithmVersion,
            metadata.Nonce, metadata.Tag, DateTimeOffset.UtcNow);
        var persistedJson = JsonSerializer.Serialize(new { metadata, storageObject });
        var diagnosticsText = string.Join("\n",
            persistedJson,
            metadata.ToString(),
            storageObject.ToString() ?? string.Empty,
            new KmsDataKeyEnvelope(Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)), KmsKeyArn, "v1").ToString());

        foreach (var secret in new[] { dekBase64, dekHex, Convert.ToHexString(dek), PlainMarker })
        {
            Assert.DoesNotContain(secret, persistedJson, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, diagnosticsText, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, captured.ToString(), StringComparison.Ordinal);
        }

        Assert.Equal(-1, blob.AsSpan().IndexOf(dek));
        Assert.Equal(-1, blob.AsSpan().IndexOf(Encoding.UTF8.GetBytes(PlainMarker)));
        Assert.DoesNotContain("WrappedKey", persistedJson, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(metadata.KeyId, keyReference.KeyId);
        Assert.All(Assert.Single(kms.DecryptedKeysSnapshot), value => Assert.Equal((byte)0, value));
        Assert.All(kms.IssuedKeys, value => Assert.All(value, b => Assert.Equal((byte)0, b)));
    }

    [Fact]
    public async Task Key_version_rotation_retains_old_ciphertext_compatibility_and_rejects_tamper_or_cross_object_100_percent()
    {
        var profile = CreateEnvelopeProfile();
        var keyReference = StorageEncryptionKeyResolver.Resolve(profile);
        var kms = new RotatingTestKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(kms);
        var aad = new ObjectEncryptionAad(TenantId, profile.Id, ObjectId);
        var payload = Encoding.UTF8.GetBytes($"{PlainMarker}|rotation");

        var (firstMetadata, firstBlob) = await EncryptAsync(encryptor, payload, aad, keyReference);
        Assert.Equal("v1", kms.LastKeyVersion);
        kms.CurrentVersion = "v2";
        var (secondMetadata, secondBlob) = await EncryptAsync(encryptor, payload, aad, keyReference);
        Assert.Equal("v2", kms.LastKeyVersion);

        Assert.False(firstBlob.AsSpan().SequenceEqual(secondBlob));
        Assert.NotEqual(firstMetadata.Nonce, secondMetadata.Nonce);
        Assert.Equal(firstMetadata.KeyId, secondMetadata.KeyId);
        Assert.Equal(keyReference.KeyId, firstMetadata.KeyId);

        using (var input = new MemoryStream(firstBlob))
        using (var plaintext = new MemoryStream())
        {
            await encryptor.DecryptAsync(input, plaintext, firstMetadata, aad, keyReference);
            Assert.Equal(payload, plaintext.ToArray());
        }

        using (var input = new MemoryStream(secondBlob))
        using (var plaintext = new MemoryStream())
        {
            await encryptor.DecryptAsync(input, plaintext, secondMetadata, aad, keyReference);
            Assert.Equal(payload, plaintext.ToArray());
        }

        var crossObjectRejected = 0;
        foreach (var mismatchedAad in new[]
                 {
                     new ObjectEncryptionAad(TenantId, profile.Id, Guid.NewGuid()),
                     new ObjectEncryptionAad(Guid.NewGuid(), profile.Id, ObjectId),
                     new ObjectEncryptionAad(TenantId, Guid.NewGuid(), ObjectId),
                 })
        {
            using var outputStream = new MemoryStream();
            var exception = await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(() =>
                encryptor.DecryptAsync(new MemoryStream(firstBlob), outputStream, firstMetadata, mismatchedAad, keyReference));
            Assert.Equal(0, outputStream.Length);
            Assert.DoesNotContain(Convert.ToBase64String(kms.LastPlaintextKeySnapshot), exception.ToString(), StringComparison.Ordinal);
            if (exception is StorageEncryptionIntegrityException) crossObjectRejected++;
        }

        var tampered = (byte[])firstBlob.Clone();
        tampered[^1] ^= 0x01;
        using (var outputStream = new MemoryStream())
        {
            var exception = await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(() =>
                encryptor.DecryptAsync(new MemoryStream(tampered), outputStream, firstMetadata, aad, keyReference));
            Assert.Equal(0, outputStream.Length);
            Assert.DoesNotContain(Convert.ToBase64String(kms.LastPlaintextKeySnapshot), exception.ToString(), StringComparison.Ordinal);
        }

        Assert.Equal(3, crossObjectRejected);
        Assert.NotEmpty(kms.DecryptedKeysSnapshot);
        Assert.All(kms.DecryptedKeysSnapshot, value => Assert.All(value, b => Assert.Equal((byte)0, b)));
        Assert.All(kms.IssuedKeys, value => Assert.All(value, b => Assert.Equal((byte)0, b)));
        output.WriteLine(
            "T05S04_KEY_ROTATION_COMPAT=PASS versions=v1,v2 old_ciphertext_readable_after_rotation=true " +
            $"cross_object_rejected={crossObjectRejected}/3 tampered_rejected=true plaintext_bytes_on_failure=0");
    }

    private static async Task<(EnvelopeEncryptionMetadata Metadata, byte[] Blob)> EncryptAsync(
        IObjectEnvelopeEncryptor encryptor, byte[] payload, ObjectEncryptionAad aad,
        StorageEncryptionKeyReference keyReference)
    {
        using var plaintext = new MemoryStream(payload);
        using var ciphertext = new MemoryStream();
        var metadata = await encryptor.EncryptAsync(plaintext, ciphertext, aad, keyReference);
        return (metadata, ciphertext.ToArray());
    }

    private static StorageProfile CreateEnvelopeProfile() => StorageProfile.Create(
        TenantId, ProfileId, "s04-envelope-profile", StorageProviderType.S3,
        "https://s3.ap-southeast-1.amazonaws.com", "ap-southeast-1", "cvna-s04-bucket", "tenant/s04/",
        "vault://kv/cvna/s3", StorageEncryptionMode.EnvelopeAesGcm, LocalKekRef,
        true, true, true, StorageLifecycleClass.Standard);

    private sealed class RotatingTestKmsProvider : IKmsProvider
    {
        private readonly byte[] _dek = Enumerable.Range(0, KmsDataKey.PlaintextKeyBytes)
            .Select(index => (byte)(0xA5 - index * 7)).ToArray();
        private readonly List<byte[]> _issuedKeys = [];
        private readonly List<byte[]> _decryptedKeys = [];

        public string CurrentVersion { get; set; } = "v1";
        public string? LastKeyVersion { get; private set; }
        public byte[] LastPlaintextKeySnapshot { get; private set; } = [];
        public IReadOnlyList<byte[]> IssuedKeys => _issuedKeys;
        public IReadOnlyList<byte[]> DecryptedKeysSnapshot => _decryptedKeys;

        public Task<KmsKeyDescriptor> DescribeKeyAsync(
            StorageEncryptionKeyReference keyReference, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new KmsKeyDescriptor(keyReference.KeyId, CurrentVersion));
        }

        public Task<KmsDataKey> GenerateDataKeyAsync(
            StorageEncryptionKeyReference keyReference, ObjectEncryptionAad aad,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var version = CurrentVersion;
            LastKeyVersion = version;
            var wrapped = Wrap(keyReference.KeyId, version, _dek, aad.ToCanonicalBytes());
            var envelope = new KmsDataKeyEnvelope(Convert.ToBase64String(wrapped), keyReference.KeyId, version);
            LastPlaintextKeySnapshot = _dek.ToArray();
            var issued = _dek.ToArray();
            _issuedKeys.Add(issued);
            return Task.FromResult(new KmsDataKey(issued, envelope));
        }

        public Task<byte[]> DecryptDataKeyAsync(
            StorageEncryptionKeyReference keyReference, KmsDataKeyEnvelope envelope,
            ObjectEncryptionAad aad, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var version = envelope.KeyVersion ?? "v1";
                var plaintext = Unwrap(
                    keyReference.KeyId, version, Convert.FromBase64String(envelope.WrappedKey), aad.ToCanonicalBytes());
                _decryptedKeys.Add(plaintext);
                return Task.FromResult(plaintext);
            }
            catch (CryptographicException exception)
            {
                return Task.FromException<byte[]>(exception);
            }
        }

        private static byte[] Wrap(string keyId, string version, byte[] plaintext, byte[] context)
        {
            const int nonceLength = 12;
            const int tagLength = 16;
            var wrapped = new byte[nonceLength + plaintext.Length + tagLength];
            var nonce = wrapped.AsSpan(0, nonceLength);
            var ciphertext = wrapped.AsSpan(nonceLength, plaintext.Length);
            var tag = wrapped.AsSpan(nonceLength + plaintext.Length, tagLength);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(DeriveKek(keyId, version), tagLength);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, context);
            return wrapped;
        }

        private static byte[] Unwrap(string keyId, string version, byte[] wrapped, byte[] context)
        {
            const int nonceLength = 12;
            const int tagLength = 16;
            if (wrapped.Length != nonceLength + KmsDataKey.PlaintextKeyBytes + tagLength)
            {
                throw new CryptographicException("封装数据密钥长度非法。");
            }

            var plaintext = new byte[KmsDataKey.PlaintextKeyBytes];
            using var aes = new AesGcm(DeriveKek(keyId, version), tagLength);
            aes.Decrypt(
                wrapped.AsSpan(0, nonceLength),
                wrapped.AsSpan(nonceLength, KmsDataKey.PlaintextKeyBytes),
                wrapped.AsSpan(nonceLength + KmsDataKey.PlaintextKeyBytes, tagLength),
                plaintext,
                context);
            return plaintext;
        }

        private static byte[] DeriveKek(string keyId, string version) =>
            SHA256.HashData(Encoding.UTF8.GetBytes($"cvna-s04-test-kek|{keyId}|{version}"));
    }
}
