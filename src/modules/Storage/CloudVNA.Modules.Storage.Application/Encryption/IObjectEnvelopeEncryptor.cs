using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Encryption;

/// <summary>信封加密对象的持久化元数据；与 StorageObject 的加密字段一一对应。</summary>
public sealed record EnvelopeEncryptionMetadata
{
    public EnvelopeEncryptionMetadata(string keyId, string algorithmVersion, string nonce, string tag)
    {
        if (string.IsNullOrWhiteSpace(keyId) || keyId.Length > StorageObject.EncryptionKeyIdMaxLength)
            throw new ArgumentException("KeyId 非法。", nameof(keyId));
        if (!string.Equals(algorithmVersion, StorageObject.EnvelopeAesGcmAlgVersion, StringComparison.Ordinal))
            throw new ArgumentException("仅支持 AES-256-GCM:v1。", nameof(algorithmVersion));
        if (!IsCanonicalBase64(nonce, StorageObject.EnvelopeNonceByteLength))
            throw new ArgumentException("Nonce 必须是 12 字节规范 Base64。", nameof(nonce));
        if (!IsCanonicalBase64(tag, StorageObject.EnvelopeTagByteLength))
            throw new ArgumentException("Tag 必须是 16 字节规范 Base64。", nameof(tag));
        KeyId = keyId;
        AlgorithmVersion = algorithmVersion;
        Nonce = nonce;
        Tag = tag;
    }
    public string KeyId { get; }
    public string AlgorithmVersion { get; }
    public string Nonce { get; }
    public string Tag { get; }
    private static bool IsCanonicalBase64(string? value, int expectedBytes)
    {
        if (string.IsNullOrEmpty(value)) return false;
        var buffer = new byte[value.Length];
        return Convert.TryFromBase64String(value, buffer, out var written)
            && written == expectedBytes
            && string.Equals(Convert.ToBase64String(buffer, 0, written), value, StringComparison.Ordinal);
    }
}

/// <summary>
/// 信封加密端口（AES-256-GCM 数据加密 + KMS 封装 DEK）。实现必须：
/// 以 ObjectEncryptionAad 作为 AAD；解密先完成完整 AEAD 认证再输出明文；
/// 认证失败、密钥缺失或配置不完整时抛出异常且不得向明文流写入任何字节。
/// </summary>
public interface IObjectEnvelopeEncryptor
{
    Task<EnvelopeEncryptionMetadata> EncryptAsync(
        Stream plaintext, Stream ciphertext, ObjectEncryptionAad aad,
        StorageEncryptionKeyReference keyReference, CancellationToken cancellationToken = default);

    Task DecryptAsync(
        Stream ciphertext, Stream plaintext, EnvelopeEncryptionMetadata metadata,
        ObjectEncryptionAad aad, StorageEncryptionKeyReference keyReference,
        CancellationToken cancellationToken = default);
}
