using System.Security.Cryptography;

namespace CloudVNA.Modules.Storage.Application.Encryption;

/// <summary>KMS DescribeKey 结果；KeyVersion 记录密钥版本用于审计追溯（无版本概念时为 null）。</summary>
public sealed record KmsKeyDescriptor
{
    public KmsKeyDescriptor(string keyId, string? keyVersion = null)
    {
        if (string.IsNullOrWhiteSpace(keyId) || keyId.Length > StorageEncryptionKeyReference.MaxKeyIdLength
            || keyId.Any(char.IsControl))
            throw new ArgumentException("KeyId 非法。", nameof(keyId));
        if (keyVersion is { Length: > 128 } || keyVersion?.Any(char.IsControl) == true)
            throw new ArgumentException("KeyVersion 非法。", nameof(keyVersion));
        KeyId = keyId;
        KeyVersion = string.IsNullOrWhiteSpace(keyVersion) ? null : keyVersion;
    }
    public string KeyId { get; }
    public string? KeyVersion { get; }
}

/// <summary>可随对象元数据持久化的 KMS 封装数据密钥引用（仅密文，不含明文 DEK）。</summary>
public sealed record KmsDataKeyEnvelope
{
    public KmsDataKeyEnvelope(string wrappedKey, string keyId, string? keyVersion = null)
    {
        if (string.IsNullOrWhiteSpace(wrappedKey) || wrappedKey.Length > 32 * 1024
            || wrappedKey.Any(char.IsWhiteSpace) || wrappedKey.Any(char.IsControl)
            || !Convert.TryFromBase64String(wrappedKey, new byte[wrappedKey.Length], out _))
            throw new ArgumentException("WrappedKey 必须是 Base64 封装密文。", nameof(wrappedKey));
        if (string.IsNullOrWhiteSpace(keyId) || keyId.Length > StorageEncryptionKeyReference.MaxKeyIdLength
            || keyId.Any(char.IsControl))
            throw new ArgumentException("KeyId 非法。", nameof(keyId));
        if (keyVersion is { Length: > 128 } || keyVersion?.Any(char.IsControl) == true)
            throw new ArgumentException("KeyVersion 非法。", nameof(keyVersion));
        WrappedKey = wrappedKey;
        KeyId = keyId;
        KeyVersion = string.IsNullOrWhiteSpace(keyVersion) ? null : keyVersion;
    }
    public string WrappedKey { get; }
    public string KeyId { get; }
    public string? KeyVersion { get; }
}

/// <summary>KMS 生成的数据密钥：明文 DEK 仅供当次加密并在 Dispose 时清零；封装密文可持久化。</summary>
public sealed class KmsDataKey : IDisposable
{
    public const int PlaintextKeyBytes = 32;
    public const string Algorithm = "AES_256";

    private byte[]? _plaintextKey;

    public KmsDataKey(byte[] plaintextKey, KmsDataKeyEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (plaintextKey is null || plaintextKey.Length != PlaintextKeyBytes)
            throw new ArgumentException("数据密钥明文必须为 32 字节。", nameof(plaintextKey));
        _plaintextKey = plaintextKey;
        Envelope = envelope;
    }
    public ReadOnlyMemory<byte> PlaintextKey =>
        _plaintextKey ?? throw new ObjectDisposedException(nameof(KmsDataKey));
    public KmsDataKeyEnvelope Envelope { get; }
    public void Dispose()
    {
        if (_plaintextKey is null) return;
        CryptographicOperations.ZeroMemory(_plaintextKey);
        _plaintextKey = null;
    }
    public override string ToString() =>
        $"KmsDataKey(KeyId={Envelope.KeyId}, KeyVersion={Envelope.KeyVersion ?? "-"}, REDACTED)";
}

/// <summary>
/// KMS 端口（SSE-KMS 密钥解析与信封数据密钥封装）。实现必须 fail-closed：
/// 密钥未配置、不可用或权限不足时抛出异常，绝不回退明文或未认证加密；所有调用均绑定对象 AAD。
/// </summary>
public interface IKmsProvider
{
    Task<KmsKeyDescriptor> DescribeKeyAsync(
        StorageEncryptionKeyReference keyReference, CancellationToken cancellationToken = default);
    Task<KmsDataKey> GenerateDataKeyAsync(
        StorageEncryptionKeyReference keyReference, ObjectEncryptionAad aad,
        CancellationToken cancellationToken = default);

    Task<byte[]> DecryptDataKeyAsync(
        StorageEncryptionKeyReference keyReference, KmsDataKeyEnvelope envelope,
        ObjectEncryptionAad aad, CancellationToken cancellationToken = default);
}
