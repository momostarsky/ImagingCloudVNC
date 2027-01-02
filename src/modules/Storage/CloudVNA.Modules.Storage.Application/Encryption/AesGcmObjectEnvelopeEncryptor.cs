using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Encryption;

/// <summary>
/// AES-256-GCM 信封加密实现：每对象生成随机 256 位 DEK 与 12 字节 Nonce，本地数据加密后由
/// <see cref="IKmsProvider"/> 以对象 AAD 封装 DEK；封装结果置于密文头部随密文持久化。
/// 解密先完成信封头/元数据校验与 DEK 解封，再完成完整 AEAD 认证，失败时不向明文流写入任何字节。
/// </summary>
public sealed class AesGcmObjectEnvelopeEncryptor : IObjectEnvelopeEncryptor
{
    private const int TagBytes = StorageObject.EnvelopeTagByteLength;
    private const int NonceBytes = StorageObject.EnvelopeNonceByteLength;
    private const int MaxKeyIdBytes = StorageEncryptionKeyReference.MaxKeyIdLength * 4;
    private const int MaxKeyVersionBytes = 128 * 4;
    private const int MaxWrappedKeyBytes = 32 * 1024;
    private const int HeaderLengthFields = 12;
    private static readonly byte[] Magic = "CVNAENV1"u8.ToArray();
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private readonly IKmsProvider _kmsProvider;

    public AesGcmObjectEnvelopeEncryptor(IKmsProvider kmsProvider)
    {
        _kmsProvider = kmsProvider ?? throw new ArgumentNullException(nameof(kmsProvider));
    }

    public async Task<EnvelopeEncryptionMetadata> EncryptAsync(
        Stream plaintext, Stream ciphertext, ObjectEncryptionAad aad,
        StorageEncryptionKeyReference keyReference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentNullException.ThrowIfNull(aad);
        var reference = RequireEnvelopeReference(keyReference);
        if (!plaintext.CanRead) throw new ArgumentException("明文流不可读。", nameof(plaintext));
        if (!ciphertext.CanWrite) throw new ArgumentException("密文流不可写。", nameof(ciphertext));
        cancellationToken.ThrowIfCancellationRequested();

        var plaintextBytes = await ReadAllBytesAsync(plaintext, cancellationToken);
        KmsDataKey? dataKey = null;
        byte[]? encrypted = null;
        var nonce = new byte[NonceBytes];
        var tag = new byte[TagBytes];
        try
        {
            dataKey = await _kmsProvider.GenerateDataKeyAsync(reference, aad, cancellationToken);
            if (dataKey is null) throw new StorageEncryptionIntegrityException("KMS 未返回数据密钥。");
            if (!string.Equals(dataKey.Envelope.KeyId, reference.KeyId, StringComparison.Ordinal))
            {
                throw new StorageEncryptionIntegrityException("KMS 返回的数据密钥引用与 Profile 不一致。");
            }

            var header = BuildHeader(dataKey.Envelope);
            encrypted = new byte[plaintextBytes.Length];
            RandomNumberGenerator.Fill(nonce);
            using (var aes = new AesGcm(dataKey.PlaintextKey.Span, TagBytes))
            {
                aes.Encrypt(nonce, plaintextBytes, encrypted, tag, aad.ToCanonicalBytes());
            }

            await ciphertext.WriteAsync(header, cancellationToken);
            await ciphertext.WriteAsync(encrypted, cancellationToken);
            await ciphertext.FlushAsync(cancellationToken);
            return new EnvelopeEncryptionMetadata(
                reference.KeyId,
                StorageObject.EnvelopeAesGcmAlgVersion,
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(tag));
        }
        finally
        {
            dataKey?.Dispose();
            CryptographicOperations.ZeroMemory(plaintextBytes);
            if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
        }
    }

    public async Task DecryptAsync(
        Stream ciphertext, Stream plaintext, EnvelopeEncryptionMetadata metadata,
        ObjectEncryptionAad aad, StorageEncryptionKeyReference keyReference,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(aad);
        var reference = RequireEnvelopeReference(keyReference);
        if (!ciphertext.CanRead) throw new ArgumentException("密文流不可读。", nameof(ciphertext));
        if (!plaintext.CanWrite) throw new ArgumentException("明文流不可写。", nameof(plaintext));
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(metadata.KeyId, reference.KeyId, StringComparison.Ordinal))
        {
            throw new StorageEncryptionIntegrityException("信封元数据 KeyId 与 Profile 密钥引用不一致。");
        }

        var blob = await ReadAllBytesAsync(ciphertext, cancellationToken);
        byte[]? keyBytes = null;
        byte[]? decrypted = null;
        try
        {
            var (envelope, cipherOffset) = ParseHeader(blob);
            if (!string.Equals(envelope.KeyId, metadata.KeyId, StringComparison.Ordinal))
            {
                throw new StorageEncryptionIntegrityException("密文信封 KeyId 与元数据不一致。");
            }

            var nonce = Convert.FromBase64String(metadata.Nonce);
            var tag = Convert.FromBase64String(metadata.Tag);
            try
            {
                keyBytes = await _kmsProvider.DecryptDataKeyAsync(reference, envelope, aad, cancellationToken);
            }
            catch (CryptographicException exception)
            {
                throw new StorageEncryptionIntegrityException(
                    "KMS 数据密钥解封失败（封装密文、密钥引用或 AAD 不匹配）。", exception);
            }

            if (keyBytes is null || keyBytes.Length != KmsDataKey.PlaintextKeyBytes)
            {
                if (keyBytes is not null) CryptographicOperations.ZeroMemory(keyBytes);
                throw new StorageEncryptionIntegrityException("KMS 返回的数据密钥长度非法。");
            }

            decrypted = new byte[blob.Length - cipherOffset];
            try
            {
                DecryptPayload(keyBytes, nonce, tag, blob, cipherOffset, decrypted, aad);
            }
            catch (CryptographicException exception)
            {
                throw new StorageEncryptionIntegrityException(
                    "密文认证失败（密文、Nonce、Tag、AAD 或密钥不匹配）。", exception);
            }

            await plaintext.WriteAsync(decrypted, cancellationToken);
            await plaintext.FlushAsync(cancellationToken);
        }
        finally
        {
            if (keyBytes is not null) CryptographicOperations.ZeroMemory(keyBytes);
            if (decrypted is not null) CryptographicOperations.ZeroMemory(decrypted);
            CryptographicOperations.ZeroMemory(blob);
        }
    }

    private static StorageEncryptionKeyReference RequireEnvelopeReference(StorageEncryptionKeyReference? keyReference)
    {
        ArgumentNullException.ThrowIfNull(keyReference);
        if (keyReference.Mode != StorageEncryptionMode.EnvelopeAesGcm)
        {
            throw new StorageEncryptionConfigurationException(
                StorageEncryptionConfigurationException.KeyModeMismatch,
                "信封加密仅接受 EnvelopeAesGcm 加密模式。");
        }

        return keyReference;
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream source, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await source.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static byte[] BuildHeader(KmsDataKeyEnvelope envelope)
    {
        var keyId = StrictUtf8.GetBytes(envelope.KeyId);
        var keyVersion = envelope.KeyVersion is null
            ? Array.Empty<byte>()
            : StrictUtf8.GetBytes(envelope.KeyVersion);
        var wrappedKey = StrictUtf8.GetBytes(envelope.WrappedKey);
        if (keyId.Length > MaxKeyIdBytes || keyVersion.Length > MaxKeyVersionBytes || wrappedKey.Length > MaxWrappedKeyBytes)
        {
            throw new StorageEncryptionIntegrityException("KMS 数据密钥信封字段超出允许长度。");
        }

        var header = new byte[Magic.Length + HeaderLengthFields + keyId.Length + keyVersion.Length + wrappedKey.Length];
        var span = header.AsSpan();
        Magic.CopyTo(span);
        var offset = Magic.Length;
        WriteField(span, ref offset, keyId);
        WriteField(span, ref offset, keyVersion);
        WriteField(span, ref offset, wrappedKey);
        return header;
    }

    private static (KmsDataKeyEnvelope Envelope, int CipherOffset) ParseHeader(byte[] blob)
    {
        var span = blob.AsSpan();
        if (span.Length < Magic.Length + HeaderLengthFields || !span[..Magic.Length].SequenceEqual(Magic))
        {
            throw new StorageEncryptionIntegrityException("密文信封头缺失或版本不受支持。");
        }

        var offset = Magic.Length;
        var keyId = ReadField(span, ref offset, MaxKeyIdBytes);
        var keyVersion = ReadField(span, ref offset, MaxKeyVersionBytes);
        var wrappedKey = ReadField(span, ref offset, MaxWrappedKeyBytes);
        try
        {
            return (new KmsDataKeyEnvelope(wrappedKey, keyId, keyVersion), offset);
        }
        catch (ArgumentException exception)
        {
            throw new StorageEncryptionIntegrityException("密文信封头字段非法。", exception);
        }
    }

    private static void WriteField(Span<byte> destination, ref int offset, ReadOnlySpan<byte> value)
    {
        BinaryPrimitives.WriteInt32BigEndian(destination.Slice(offset, 4), value.Length);
        offset += 4;
        value.CopyTo(destination[offset..]);
        offset += value.Length;
    }

    private static string ReadField(ReadOnlySpan<byte> span, ref int offset, int maxBytes)
    {
        if (offset > span.Length - 4) throw CorruptHeader();
        var length = BinaryPrimitives.ReadInt32BigEndian(span.Slice(offset, 4));
        offset += 4;
        if (length < 0 || length > maxBytes || length > span.Length - offset) throw CorruptHeader();
        try
        {
            var value = StrictUtf8.GetString(span.Slice(offset, length));
            offset += length;
            return value;
        }
        catch (DecoderFallbackException exception)
        {
            throw new StorageEncryptionIntegrityException("密文信封头编码非法。", exception);
        }
    }

    private static void DecryptPayload(
        byte[] key, byte[] nonce, byte[] tag, byte[] blob, int offset, byte[] destination, ObjectEncryptionAad aad)
    {
        using var aes = new AesGcm(key.AsSpan(), TagBytes);
        aes.Decrypt(nonce, blob.AsSpan(offset), tag, destination, aad.ToCanonicalBytes());
    }

    private static StorageEncryptionIntegrityException CorruptHeader() => new("密文信封头长度非法。");
}
