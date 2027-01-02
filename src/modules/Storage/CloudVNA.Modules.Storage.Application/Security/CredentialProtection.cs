using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Security;

/// <summary>凭据加密 AAD：绑定租户、Profile 与版本号，防止密文跨 Profile/跨版本搬运。</summary>
public sealed record CredentialAad(Guid TenantId, Guid StorageProfileId, int VersionNo)
{
    public byte[] ToCanonicalBytes() =>
        Encoding.UTF8.GetBytes(
            string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"storage-credential:v1/{TenantId:D}/{StorageProfileId:D}/{VersionNo:D}"));
}

/// <summary>凭据 KEK 提供者；仅返回内存密钥副本，由加密器负责清零。</summary>
public interface ICredentialKeyProvider
{
    ValueTask<byte[]> GetKeyAsync(string keyId, CancellationToken cancellationToken = default);
}

/// <summary>凭据密文信封；只包含密文与公开元数据，不含任何明文字段。</summary>
public sealed record CredentialEnvelope(
    string KeyId,
    string AlgorithmVersion,
    string Nonce,
    string Ciphertext,
    string Tag)
{
    public override string ToString() =>
        $"CredentialEnvelope {{ KeyId = {KeyId}, AlgorithmVersion = {AlgorithmVersion}, CiphertextBytes = {Ciphertext.Length} }}";
}

/// <summary>AES-256-GCM 凭据保护器：每次加密随机 12 字节 Nonce，认证 AAD 绑定租户/Profile/版本。</summary>
public sealed class StorageCredentialProtector
{
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private readonly ICredentialKeyProvider _keyProvider;

    public StorageCredentialProtector(ICredentialKeyProvider keyProvider)
    {
        _keyProvider = keyProvider ?? throw new ArgumentNullException(nameof(keyProvider));
    }

    public async Task<CredentialEnvelope> ProtectAsync(
        ReadOnlyMemory<byte> plaintext,
        CredentialAad aad,
        string keyId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(aad);
        if (plaintext.IsEmpty) throw new ArgumentException("凭据明文不能为空。", nameof(plaintext));
        if (string.IsNullOrWhiteSpace(keyId)) throw new ArgumentException("keyId 不能为空。", nameof(keyId));
        var key = await AcquireKeyAsync(keyId, cancellationToken);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var tag = new byte[TagBytes];
        var ciphertext = new byte[plaintext.Length];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Encrypt(nonce, plaintext.Span, ciphertext, tag, aad.ToCanonicalBytes());
            return new CredentialEnvelope(
                keyId,
                StorageCredential.AlgorithmVersion,
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(ciphertext),
                Convert.ToBase64String(tag));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public async Task<byte[]> UnprotectAsync(
        CredentialEnvelope envelope,
        CredentialAad aad,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(aad);
        if (!string.Equals(envelope.AlgorithmVersion, StorageCredential.AlgorithmVersion, StringComparison.Ordinal))
            throw new StorageEncryptionIntegrityException("凭据密文算法版本不受支持。");
        var key = await AcquireKeyAsync(envelope.KeyId, cancellationToken);
        try
        {
            byte[] nonce;
            byte[] tag;
            byte[] ciphertext;
            try
            {
                nonce = Convert.FromBase64String(envelope.Nonce);
                tag = Convert.FromBase64String(envelope.Tag);
                ciphertext = Convert.FromBase64String(envelope.Ciphertext);
            }
            catch (FormatException exception)
            {
                throw new StorageEncryptionIntegrityException("凭据密文编码非法。", exception);
            }

            if (nonce.Length != NonceBytes || tag.Length != TagBytes)
                throw new StorageEncryptionIntegrityException("凭据 Nonce/Tag 长度非法。");
            var plaintext = new byte[ciphertext.Length];
            try
            {
                using var aes = new AesGcm(key, TagBytes);
                aes.Decrypt(nonce, ciphertext, tag, plaintext, aad.ToCanonicalBytes());
                return plaintext;
            }
            catch (CryptographicException exception)
            {
                CryptographicOperations.ZeroMemory(plaintext);
                throw new StorageEncryptionIntegrityException("凭据密文认证失败（密文、AAD 或密钥不匹配）。", exception);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private async Task<byte[]> AcquireKeyAsync(string keyId, CancellationToken cancellationToken)
    {
        var key = await _keyProvider.GetKeyAsync(keyId, cancellationToken);
        if (key is null || key.Length != KeyBytes)
        {
            if (key is not null) CryptographicOperations.ZeroMemory(key);
            throw new StorageEncryptionConfigurationException(
                StorageEncryptionConfigurationException.KeyNotConfigured, "凭据 KEK 必须为 32 字节。");
        }

        return key;
    }
}

/// <summary>凭据只写请求：禁止日志/响应回显；属性带 JsonIgnore 防止被意外序列化。</summary>
public sealed class CredentialWriteRequest
{
    public CredentialWriteRequest(string accessKeyId, string secretAccessKey, string? sessionToken = null)
    {
        if (string.IsNullOrWhiteSpace(accessKeyId) || accessKeyId.Length > 128)
            throw new ArgumentException("AccessKeyId 不能为空且不超过 128 字符。", nameof(accessKeyId));
        if (string.IsNullOrWhiteSpace(secretAccessKey) || secretAccessKey.Length > 256)
            throw new ArgumentException("SecretAccessKey 不能为空且不超过 256 字符。", nameof(secretAccessKey));
        if (sessionToken is { Length: > 2048 })
            throw new ArgumentException("SessionToken 不超过 2048 字符。", nameof(sessionToken));
        AccessKeyId = accessKeyId.Trim();
        SecretAccessKey = secretAccessKey;
        SessionToken = string.IsNullOrEmpty(sessionToken) ? null : sessionToken;
    }

    [JsonIgnore]
    public string AccessKeyId { get; }

    [JsonIgnore]
    public string SecretAccessKey { get; }

    [JsonIgnore]
    public string? SessionToken { get; }

    /// <summary>构造仅用于加密的内部明文载荷。</summary>
    public byte[] SerializePayload() =>
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string?>
        {
            ["accessKeyId"] = AccessKeyId,
            ["secretAccessKey"] = SecretAccessKey,
            ["sessionToken"] = SessionToken,
        });

    public override string ToString() => "CredentialWriteRequest { Redacted = true }";
}

/// <summary>凭据只写 API 返回元数据：不含 AccessKeyId/SecretAccessKey/SessionToken/密文字段。</summary>
public sealed record CredentialSummary(
    Guid CredentialId,
    Guid StorageProfileId,
    int VersionNo,
    CredentialStatus Status,
    string AlgorithmVersion,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ActivatedAt,
    DateTimeOffset? RetiredAt,
    DateTimeOffset? OverlapUntil,
    bool HasActiveCredential);
