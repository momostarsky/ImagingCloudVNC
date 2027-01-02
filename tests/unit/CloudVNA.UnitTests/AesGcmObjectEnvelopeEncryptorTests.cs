using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T05-S03：AES-256-GCM 信封加密、KMS 封装与对象/租户 AAD 绑定测试。</summary>
[Trait("Requirement", "CVNA-M1-T05-S03")]
public sealed class AesGcmObjectEnvelopeEncryptorTests
{
    private const string PlainMarker = "PHI-PLAINTEXT-MARKER-CVNA-S03";
    private const string KmsKeyArn = "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";
    private const string OtherKmsKeyArn = "arn:aws:kms:ap-southeast-1:123456789012:key/44444444-4444-4444-4444-444444444444";
    private const string LocalKekRef = "local-kek://cvna-dev-s03";
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ObjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly StorageEncryptionKeyReference KmsReference = new(
        StorageEncryptionMode.EnvelopeAesGcm, StorageEncryptionKeyKind.AwsKmsKey, KmsKeyArn);
    private static readonly StorageEncryptionKeyReference SseReference = new(
        StorageEncryptionMode.SseKms, StorageEncryptionKeyKind.AwsKmsKey, KmsKeyArn);

    [Fact]
    public async Task Encrypt_decrypt_roundtrip_binds_aad_and_kms_context_and_zeroizes_data_keys()
    {
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var aad = DefaultAad();
        var plaintextBytes = BuildMarkerPayload();

        using var plaintext = new MemoryStream(plaintextBytes);
        using var ciphertext = new MemoryStream();
        var metadata = await encryptor.EncryptAsync(plaintext, ciphertext, aad, KmsReference);
        var blob = ciphertext.ToArray();

        Assert.Equal(KmsReference.KeyId, metadata.KeyId);
        Assert.Equal(StorageObject.EnvelopeAesGcmAlgVersion, metadata.AlgorithmVersion);
        Assert.Equal(StorageObject.EnvelopeNonceByteLength, Convert.FromBase64String(metadata.Nonce).Length);
        Assert.Equal(StorageObject.EnvelopeTagByteLength, Convert.FromBase64String(metadata.Tag).Length);
        Assert.True(blob.Length > plaintextBytes.Length);
        Assert.Equal(-1, blob.AsSpan().IndexOf(Encoding.UTF8.GetBytes(PlainMarker)));
        var keySnapshot = Assert.Single(provider.IssuedPlaintextKeySnapshots);
        Assert.Equal(-1, blob.AsSpan().IndexOf(keySnapshot));
        Assert.DoesNotContain(Convert.ToBase64String(keySnapshot), metadata.ToString(), StringComparison.Ordinal);
        Assert.Equal(1, provider.GenerateCalls);
        Assert.Equal(0, provider.DecryptCalls);
        Assert.Equal(aad, Assert.Single(provider.GenerateAads));
        Assert.All(Assert.Single(provider.IssuedPlaintextKeys), value => Assert.Equal((byte)0, value));

        var storageObject = StorageObject.Create(
            CreateProfile(), ObjectId, "v1", blob.Length,
            Convert.ToHexString(SHA256.HashData(blob)).ToLowerInvariant(), "etag-s03",
            StorageEncryptionMode.EnvelopeAesGcm, metadata.KeyId, metadata.AlgorithmVersion,
            metadata.Nonce, metadata.Tag, DateTimeOffset.UtcNow);
        Assert.Equal(StorageEncryptionMode.EnvelopeAesGcm, storageObject.EncryptionMode);
        Assert.Equal(metadata.KeyId, storageObject.EncryptionKeyId);
        Assert.Equal(metadata.AlgorithmVersion, storageObject.EncryptionAlgVersion);
        Assert.Equal(metadata.Nonce, storageObject.Nonce);
        Assert.Equal(metadata.Tag, storageObject.Tag);

        using var encryptedInput = new MemoryStream(blob);
        using var decrypted = new MemoryStream();
        await encryptor.DecryptAsync(encryptedInput, decrypted, metadata, aad, KmsReference);

        Assert.Equal(plaintextBytes, decrypted.ToArray());
        Assert.Equal(1, provider.DecryptCalls);
        Assert.Equal(aad, Assert.Single(provider.DecryptAads));
        Assert.Equal(Assert.Single(provider.GeneratedEnvelopes), Assert.Single(provider.DecryptEnvelopes));
        Assert.All(Assert.Single(provider.DecryptedKeys), value => Assert.Equal((byte)0, value));
    }

    [Theory]
    [InlineData(KmsKeyArn, StorageEncryptionKeyKind.AwsKmsKey)]
    [InlineData("alias/cvna-envelope", StorageEncryptionKeyKind.AwsKmsAlias)]
    [InlineData(LocalKekRef, StorageEncryptionKeyKind.LocalKek)]
    public async Task Envelope_roundtrips_for_all_supported_key_reference_kinds(
        string keyId, StorageEncryptionKeyKind kind)
    {
        var reference = new StorageEncryptionKeyReference(StorageEncryptionMode.EnvelopeAesGcm, kind, keyId);
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var payload = BuildMarkerPayload();

        var (metadata, blob) = await EncryptAsync(encryptor, payload, reference);
        var generatedEnvelope = Assert.Single(provider.GeneratedEnvelopes);
        Assert.Equal(keyId, metadata.KeyId);
        Assert.Equal("v1", generatedEnvelope.KeyVersion);
        Assert.True(generatedEnvelope.WrappedKey.Length > 0);

        using var input = new MemoryStream(blob);
        using var output = new MemoryStream();
        await encryptor.DecryptAsync(input, output, metadata, DefaultAad(), reference);

        Assert.Equal(payload, output.ToArray());
        var decryptedEnvelope = Assert.Single(provider.DecryptEnvelopes);
        Assert.Equal(keyId, decryptedEnvelope.KeyId);
        Assert.Equal("v1", decryptedEnvelope.KeyVersion);
        Assert.Equal(generatedEnvelope, decryptedEnvelope);
    }

    [Fact]
    public async Task Encrypt_generates_unique_nonce_and_ciphertext_and_roundtrips_empty_and_binary_payloads()
    {
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var binary = Enumerable.Range(0, 2048).Select(index => (byte)(index % 256)).ToArray();

        foreach (var payload in new[] { Array.Empty<byte>(), binary, BuildMarkerPayload() })
        {
            var first = await EncryptAsync(encryptor, payload, KmsReference);
            var second = await EncryptAsync(encryptor, payload, KmsReference);

            Assert.NotEqual(first.Metadata.Nonce, second.Metadata.Nonce);
            Assert.NotEqual(first.Metadata.Tag, second.Metadata.Tag);
            Assert.False(first.Blob.AsSpan().SequenceEqual(second.Blob));
            Assert.True(first.Blob.Length > 0);

            using var input = new MemoryStream(first.Blob);
            using var output = new MemoryStream();
            await encryptor.DecryptAsync(input, output, first.Metadata, DefaultAad(), KmsReference);
            Assert.Equal(payload, output.ToArray());
        }
    }

    [Fact]
    public async Task Cross_object_tenant_profile_move_is_rejected_100_percent_by_bound_kms_context()
    {
        await AssertAadMismatchRejectedAsync(new AadBoundLocalKmsProvider());
    }

    [Fact]
    public async Task Cross_object_tenant_profile_move_is_rejected_100_percent_by_aes_gcm_even_if_kms_ignores_context()
    {
        await AssertAadMismatchRejectedAsync(new AadBoundLocalKmsProvider { BindAadToKeyWrap = false });
    }

    [Fact]
    public async Task Tampered_ciphertext_metadata_or_header_fails_closed_100_percent_with_zero_plaintext()
    {
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var (metadata, blob) = await EncryptAsync(encryptor, BuildMarkerPayload(), KmsReference);
        var envelope = Assert.Single(provider.GeneratedEnvelopes);
        var keyIdBytes = Encoding.UTF8.GetByteCount(envelope.KeyId);
        var keyVersionBytes = Encoding.UTF8.GetByteCount(envelope.KeyVersion ?? string.Empty);
        var wrappedBytes = Encoding.UTF8.GetByteCount(envelope.WrappedKey);
        var wrappedStart = 8 + 4 + keyIdBytes + 4 + keyVersionBytes + 4;
        var headerLength = wrappedStart + wrappedBytes;

        var tailTampered = (byte[])blob.Clone();
        tailTampered[^1] ^= 0x01;
        var firstCipherTampered = (byte[])blob.Clone();
        firstCipherTampered[headerLength] ^= 0x01;
        var truncated = blob[..^1];
        var appended = blob.Concat(new byte[] { 0x00 }).ToArray();
        var magicTampered = (byte[])blob.Clone();
        magicTampered[0] ^= 0xFF;
        var lengthTampered = (byte[])blob.Clone();
        BinaryPrimitives.WriteInt32BigEndian(lengthTampered.AsSpan(8, 4), int.MaxValue);
        var keyIdHeaderTampered = (byte[])blob.Clone();
        keyIdHeaderTampered[12] = keyIdHeaderTampered[12] == (byte)'a' ? (byte)'b' : (byte)'a';
        var wrappedKeyTampered = (byte[])blob.Clone();
        wrappedKeyTampered[wrappedStart + 4] = wrappedKeyTampered[wrappedStart + 4] == (byte)'A' ? (byte)'B' : (byte)'A';
        var tagTampered = new EnvelopeEncryptionMetadata(
            metadata.KeyId, metadata.AlgorithmVersion, metadata.Nonce,
            Convert.ToBase64String(FlipBase64(metadata.Tag)));
        var nonceTampered = new EnvelopeEncryptionMetadata(
            metadata.KeyId, metadata.AlgorithmVersion,
            Convert.ToBase64String(FlipBase64(metadata.Nonce)), metadata.Tag);
        var keyIdTampered = new EnvelopeEncryptionMetadata(
            OtherKmsKeyArn, metadata.AlgorithmVersion, metadata.Nonce, metadata.Tag);

        var attempts = new (string Name, byte[] Blob, EnvelopeEncryptionMetadata Metadata)[]
        {
            ("ciphertext-tail", tailTampered, metadata),
            ("ciphertext-first-byte", firstCipherTampered, metadata),
            ("ciphertext-truncated", truncated, metadata),
            ("ciphertext-appended", appended, metadata),
            ("header-magic", magicTampered, metadata),
            ("header-length", lengthTampered, metadata),
            ("header-keyid", keyIdHeaderTampered, metadata),
            ("header-wrapped-key", wrappedKeyTampered, metadata),
            ("metadata-tag", blob, tagTampered),
            ("metadata-nonce", blob, nonceTampered),
            ("metadata-keyid", blob, keyIdTampered),
        };

        var rejected = 0;
        foreach (var attempt in attempts)
        {
            using var input = new MemoryStream(attempt.Blob);
            using var output = new MemoryStream();
            Exception? caught = null;
            try
            {
                await encryptor.DecryptAsync(input, output, attempt.Metadata, DefaultAad(), KmsReference);
            }
            catch (Exception exception)
            {
                caught = exception;
            }

            Assert.True(
                caught is StorageEncryptionIntegrityException,
                $"{attempt.Name} 未按完整性失败处理：{caught?.GetType().Name ?? "none"}");
            Assert.Equal(0, output.Length);
            if (caught is StorageEncryptionIntegrityException) rejected++;
        }

        Assert.Equal(attempts.Length, rejected);
    }

    [Fact]
    public async Task Decrypt_rejects_wrong_key_reference_mode_or_key_id_before_kms_and_fails_closed()
    {
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var (metadata, blob) = await EncryptAsync(encryptor, BuildMarkerPayload(), KmsReference);

        var sseException = await AssertDecryptFailsAsync<StorageEncryptionConfigurationException>(
            encryptor, blob, metadata, DefaultAad(), SseReference);
        Assert.Equal(StorageEncryptionConfigurationException.KeyModeMismatch, sseException.ErrorCode);
        Assert.Equal(0, provider.DecryptCalls);

        var wrongKeyReference = new StorageEncryptionKeyReference(
            StorageEncryptionMode.EnvelopeAesGcm, StorageEncryptionKeyKind.LocalKek, LocalKekRef);
        await AssertDecryptFailsAsync<StorageEncryptionIntegrityException>(
            encryptor, blob, metadata, DefaultAad(), wrongKeyReference);
        Assert.Equal(0, provider.DecryptCalls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    public async Task Decrypt_rejects_invalid_kms_returned_key_length_and_zeroizes_key_buffer(int keyLength)
    {
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var (metadata, blob) = await EncryptAsync(encryptor, BuildMarkerPayload(), KmsReference);
        provider.DecryptKeyLengthOverride = keyLength;

        await AssertDecryptFailsAsync<StorageEncryptionIntegrityException>(
            encryptor, blob, metadata, DefaultAad(), KmsReference);

        var returned = Assert.Single(provider.DecryptedKeys);
        Assert.All(returned, value => Assert.Equal((byte)0, value));
    }

    [Fact]
    public async Task Decrypt_propagates_non_cryptographic_kms_failure_without_writing_plaintext()
    {
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var (metadata, blob) = await EncryptAsync(encryptor, BuildMarkerPayload(), KmsReference);
        provider.DecryptFailure = new IOException("KMS unavailable");

        using var input = new MemoryStream(blob);
        using var output = new MemoryStream();
        await Assert.ThrowsAsync<IOException>(
            () => encryptor.DecryptAsync(input, output, metadata, DefaultAad(), KmsReference));
        Assert.Equal(0, output.Length);
    }

    [Fact]
    public async Task Encrypt_rejects_sse_kms_reference_before_kms_call()
    {
        var provider = new AadBoundLocalKmsProvider();
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        using var plaintext = new MemoryStream(BuildMarkerPayload());
        using var ciphertext = new MemoryStream();

        var exception = await Assert.ThrowsAsync<StorageEncryptionConfigurationException>(
            () => encryptor.EncryptAsync(plaintext, ciphertext, DefaultAad(), SseReference));

        Assert.Equal(StorageEncryptionConfigurationException.KeyModeMismatch, exception.ErrorCode);
        Assert.Equal(0, provider.GenerateCalls);
        Assert.Equal(0, ciphertext.Length);
    }

    [Fact]
    public async Task Encrypt_fails_closed_when_kms_returns_mismatched_key_id_without_writing_ciphertext()
    {
        var provider = new AadBoundLocalKmsProvider { EnvelopeKeyIdOverride = OtherKmsKeyArn };
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        using var plaintext = new MemoryStream(BuildMarkerPayload());
        using var ciphertext = new MemoryStream();

        await Assert.ThrowsAsync<StorageEncryptionIntegrityException>(
            () => encryptor.EncryptAsync(plaintext, ciphertext, DefaultAad(), KmsReference));

        Assert.Equal(1, provider.GenerateCalls);
        Assert.Equal(0, ciphertext.Length);
        Assert.All(Assert.Single(provider.IssuedPlaintextKeys), value => Assert.Equal((byte)0, value));
    }

    [Fact]
    public async Task Envelope_encryptor_guards_null_arguments_and_stream_capabilities()
    {
        Assert.Throws<ArgumentNullException>(() => new AesGcmObjectEnvelopeEncryptor(null!));
        var encryptor = new AesGcmObjectEnvelopeEncryptor(new AadBoundLocalKmsProvider());
        var metadata = new EnvelopeEncryptionMetadata(
            KmsKeyArn, StorageObject.EnvelopeAesGcmAlgVersion,
            Convert.ToBase64String(new byte[StorageObject.EnvelopeNonceByteLength]),
            Convert.ToBase64String(new byte[StorageObject.EnvelopeTagByteLength]));

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.EncryptAsync(null!, new MemoryStream(), DefaultAad(), KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.EncryptAsync(new MemoryStream(), null!, DefaultAad(), KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.EncryptAsync(new MemoryStream(), new MemoryStream(), null!, KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.EncryptAsync(new MemoryStream(), new MemoryStream(), DefaultAad(), null!));
        await Assert.ThrowsAsync<ArgumentException>(
            () => encryptor.EncryptAsync(
                new MemoryStream(), new MemoryStream(Array.Empty<byte>(), writable: false), DefaultAad(), KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.DecryptAsync(null!, new MemoryStream(), metadata, DefaultAad(), KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.DecryptAsync(new MemoryStream(), null!, metadata, DefaultAad(), KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.DecryptAsync(new MemoryStream(), new MemoryStream(), null!, DefaultAad(), KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.DecryptAsync(new MemoryStream(), new MemoryStream(), metadata, null!, KmsReference));
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => encryptor.DecryptAsync(new MemoryStream(), new MemoryStream(), metadata, DefaultAad(), null!));
    }

    private static async Task AssertAadMismatchRejectedAsync(AadBoundLocalKmsProvider provider)
    {
        var encryptor = new AesGcmObjectEnvelopeEncryptor(provider);
        var (metadata, blob) = await EncryptAsync(encryptor, BuildMarkerPayload(), KmsReference);
        var mismatches = new[]
        {
            new ObjectEncryptionAad(TenantA, ProfileId, Guid.NewGuid()),
            new ObjectEncryptionAad(Guid.NewGuid(), ProfileId, ObjectId),
            new ObjectEncryptionAad(TenantA, Guid.NewGuid(), ObjectId),
        };

        var rejected = 0;
        foreach (var mismatchedAad in mismatches)
        {
            using var input = new MemoryStream(blob);
            using var output = new MemoryStream();
            Exception? caught = null;
            try
            {
                await encryptor.DecryptAsync(input, output, metadata, mismatchedAad, KmsReference);
            }
            catch (Exception exception)
            {
                caught = exception;
            }

            Assert.IsType<StorageEncryptionIntegrityException>(caught);
            Assert.Equal(0, output.Length);
            if (caught is StorageEncryptionIntegrityException) rejected++;
        }

        Assert.Equal(mismatches.Length, rejected);
    }

    private static async Task<(EnvelopeEncryptionMetadata Metadata, byte[] Blob)> EncryptAsync(
        AesGcmObjectEnvelopeEncryptor encryptor, byte[] payload, StorageEncryptionKeyReference keyReference)
    {
        using var plaintext = new MemoryStream(payload);
        using var ciphertext = new MemoryStream();
        var metadata = await encryptor.EncryptAsync(plaintext, ciphertext, DefaultAad(), keyReference);
        return (metadata, ciphertext.ToArray());
    }

    private static async Task<TException> AssertDecryptFailsAsync<TException>(
        AesGcmObjectEnvelopeEncryptor encryptor, byte[] blob, EnvelopeEncryptionMetadata metadata,
        ObjectEncryptionAad aad, StorageEncryptionKeyReference keyReference)
        where TException : Exception
    {
        using var input = new MemoryStream(blob);
        using var output = new MemoryStream();
        var exception = await Assert.ThrowsAsync<TException>(
            () => encryptor.DecryptAsync(input, output, metadata, aad, keyReference));
        Assert.Equal(0, output.Length);
        return exception;
    }

    private static byte[] FlipBase64(string value)
    {
        var bytes = Convert.FromBase64String(value);
        bytes[0] ^= 0x01;
        return bytes;
    }

    private static ObjectEncryptionAad DefaultAad() => new(TenantA, ProfileId, ObjectId);

    private static byte[] BuildMarkerPayload() =>
        Encoding.UTF8.GetBytes($"{PlainMarker}|{new string('P', 48)}|tail");

    private static StorageProfile CreateProfile() => StorageProfile.Create(
        TenantA,
        ProfileId,
        "primary",
        StorageProviderType.S3,
        "https://s3.ap-southeast-1.amazonaws.com",
        "ap-southeast-1",
        "cvna-e1-primary",
        "hospital-a/prod/",
        "vault://kv/cvna/s3",
        StorageEncryptionMode.EnvelopeAesGcm,
        KmsKeyArn,
        defaultForNewObjects: true,
        readEnabled: true,
        writeEnabled: true,
        StorageLifecycleClass.Standard);

    private sealed class AadBoundLocalKmsProvider : IKmsProvider
    {
        private readonly Dictionary<string, byte[]> _keks = new(StringComparer.Ordinal);

        public bool BindAadToKeyWrap { get; init; } = true;
        public string? EnvelopeKeyIdOverride { get; set; }
        public int? DecryptKeyLengthOverride { get; set; }
        public Exception? DecryptFailure { get; set; }
        public int GenerateCalls { get; private set; }
        public int DecryptCalls { get; private set; }
        public List<byte[]> IssuedPlaintextKeys { get; } = [];
        public List<byte[]> IssuedPlaintextKeySnapshots { get; } = [];
        public List<byte[]> DecryptedKeys { get; } = [];
        public List<ObjectEncryptionAad> GenerateAads { get; } = [];
        public List<ObjectEncryptionAad> DecryptAads { get; } = [];
        public List<KmsDataKeyEnvelope> GeneratedEnvelopes { get; } = [];
        public List<KmsDataKeyEnvelope> DecryptEnvelopes { get; } = [];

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
            GenerateCalls++;
            GenerateAads.Add(aad);
            var dek = RandomNumberGenerator.GetBytes(KmsDataKey.PlaintextKeyBytes);
            IssuedPlaintextKeys.Add(dek);
            IssuedPlaintextKeySnapshots.Add(dek.ToArray());
            var wrappedKey = Wrap(GetKek(keyReference.KeyId), dek, aad);
            var envelope = new KmsDataKeyEnvelope(
                Convert.ToBase64String(wrappedKey), EnvelopeKeyIdOverride ?? keyReference.KeyId, "v1");
            GeneratedEnvelopes.Add(envelope);
            return Task.FromResult(new KmsDataKey(dek, envelope));
        }

        public Task<byte[]> DecryptDataKeyAsync(
            StorageEncryptionKeyReference keyReference, KmsDataKeyEnvelope envelope,
            ObjectEncryptionAad aad, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DecryptCalls++;
            DecryptAads.Add(aad);
            DecryptEnvelopes.Add(envelope);
            if (DecryptFailure is not null) return Task.FromException<byte[]>(DecryptFailure);
            if (DecryptKeyLengthOverride is int length)
            {
                var wrong = new byte[length];
                wrong.AsSpan().Fill(0x5A);
                DecryptedKeys.Add(wrong);
                return Task.FromResult(wrong);
            }

            try
            {
                var unwrapped = Unwrap(
                    GetKek(envelope.KeyId), Convert.FromBase64String(envelope.WrappedKey), aad);
                DecryptedKeys.Add(unwrapped);
                return Task.FromResult(unwrapped);
            }
            catch (CryptographicException exception)
            {
                return Task.FromException<byte[]>(exception);
            }
        }

        private byte[] GetKek(string keyId)
        {
            if (!_keks.TryGetValue(keyId, out var kek))
            {
                kek = RandomNumberGenerator.GetBytes(KmsDataKey.PlaintextKeyBytes);
                _keks[keyId] = kek;
            }

            return kek;
        }

        private byte[] Wrap(byte[] kek, byte[] plaintextKey, ObjectEncryptionAad aad)
        {
            const int nonceLength = 12;
            const int tagLength = 16;
            var wrapped = new byte[nonceLength + plaintextKey.Length + tagLength];
            var nonce = wrapped.AsSpan(0, nonceLength);
            var ciphertext = wrapped.AsSpan(nonceLength, plaintextKey.Length);
            var tag = wrapped.AsSpan(nonceLength + plaintextKey.Length, tagLength);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(kek.AsSpan(), tagLength);
            aes.Encrypt(nonce, plaintextKey, ciphertext, tag, ContextBytes(aad));
            return wrapped;
        }

        private byte[] Unwrap(byte[] kek, byte[] wrapped, ObjectEncryptionAad aad)
        {
            const int nonceLength = 12;
            const int tagLength = 16;
            if (wrapped.Length != nonceLength + KmsDataKey.PlaintextKeyBytes + tagLength)
            {
                throw new CryptographicException("封装数据密钥长度非法。");
            }

            var plaintextKey = new byte[KmsDataKey.PlaintextKeyBytes];
            using var aes = new AesGcm(kek.AsSpan(), tagLength);
            aes.Decrypt(
                wrapped.AsSpan(0, nonceLength),
                wrapped.AsSpan(nonceLength, KmsDataKey.PlaintextKeyBytes),
                wrapped.AsSpan(nonceLength + KmsDataKey.PlaintextKeyBytes, tagLength),
                plaintextKey,
                ContextBytes(aad));
            return plaintextKey;
        }

        private byte[] ContextBytes(ObjectEncryptionAad aad)
        {
            if (!BindAadToKeyWrap) return [];
            var context = aad.ToKmsEncryptionContext();
            var canonical = string.Join(
                "\n",
                context.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => $"{pair.Key}={pair.Value}"));
            return Encoding.UTF8.GetBytes(canonical);
        }
    }
}
