using System.Text.RegularExpressions;
using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Storage.Domain;

/// <summary>
/// StorageObject 元数据模型：持久化内容 SHA-256、objectVersionId 与传输 ETag 等字段。
/// <para>
/// 哈希语义边界：<see cref="Sha256"/> 是对最终写入 BYOS 的完整字节计算的内容完整性证明；
/// <see cref="ETag"/> 仅作传输一致性与条件请求（如 If-Match）参考，<b>绝不等于 SHA-256，也不得作为内容哈希证明</b>。
/// </para>
/// </summary>
public sealed class StorageObject : TenantScopedEntity
{
    public const int Sha256HexLength = 64;
    public const int ObjectVersionIdMaxLength = 1024;
    public const int ETagMaxLength = 256;
    public const int EncryptionKeyIdMaxLength = 512;
    public const int EncryptionAlgVersionMaxLength = 64;
    public const int EnvelopeFieldMaxLength = 256;
    public const string EnvelopeAesGcmAlgVersion = "AES-256-GCM:v1";
    public const int EnvelopeNonceByteLength = 12;
    public const int EnvelopeTagByteLength = 16;

    private static readonly Regex ETagRegex = new(
        @"^[\x21\x23-\x7E]{1,256}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ObjectVersionIdRegex = new(
        @"^[\x21-\x7E]{1,1024}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EncryptionAlgVersionRegex = new(
        @"^[A-Za-z0-9][A-Za-z0-9._:/\-]{0,63}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EnvelopeNonceRegex = new(
        @"^[A-Za-z0-9+/]{16}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EnvelopeTagRegex = new(
        @"^[A-Za-z0-9+/]{22}==\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private StorageObject()
    {
    }

    private StorageObject(
        StorageProfile profile,
        Guid id,
        string objectVersionId,
        long byteSize,
        string sha256,
        string eTag,
        StorageEncryptionMode encryptionMode,
        string encryptionKeyId,
        string encryptionAlgVersion,
        string? nonce,
        string? tag,
        DateTimeOffset createdAt) : base(profile.TenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("StorageObjectId 不能为空。", nameof(id));
        if (byteSize < 0) throw new ArgumentOutOfRangeException(nameof(byteSize), "ByteSize 不能为负数。");
        if (!Enum.IsDefined(encryptionMode)) throw new ArgumentException("加密模式非法。", nameof(encryptionMode));

        var algVersion = ValidateEncryptionAlgVersion(encryptionAlgVersion);
        ValidateEnvelopeFields(encryptionMode, algVersion, nonce, tag);

        Id = id;
        StorageProfileId = profile.Id;
        Bucket = profile.BucketName;
        ObjectKey = new ObjectKeyBuilder(profile.TenantId, profile.KeyPrefix).Build(id);
        ObjectVersionId = ValidateObjectVersionId(objectVersionId);
        ByteSize = byteSize;
        Sha256 = NormalizeSha256(sha256);
        ETag = ValidateETag(eTag);
        EncryptionMode = encryptionMode;
        EncryptionKeyId = ValidateEncryptionKeyId(encryptionKeyId);
        EncryptionAlgVersion = algVersion;
        Nonce = nonce;
        Tag = tag;
        CreatedAt = NormalizeCreatedAt(createdAt);
    }

    /// <summary>
    /// 基于已选定且归属明确的 <see cref="StorageProfile"/> 创建不可变元数据：TenantId、StorageProfileId、
    /// Bucket 与 ObjectKey 均从同一 Profile 派生，ObjectKey 强制使用该 Profile 的 profileKeyPrefix 生成。
    /// </summary>
    public static StorageObject Create(
        StorageProfile profile,
        Guid id,
        string objectVersionId,
        long byteSize,
        string sha256,
        string eTag,
        StorageEncryptionMode encryptionMode,
        string encryptionKeyId,
        string encryptionAlgVersion,
        string? nonce,
        string? tag,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new StorageObject(profile, id, objectVersionId, byteSize, sha256, eTag,
            encryptionMode, encryptionKeyId, encryptionAlgVersion, nonce, tag, createdAt);
    }

    public Guid Id { get; private set; }

    public Guid StorageProfileId { get; private set; }

    /// <summary>对象所在 BYOS Bucket；从同租户 StorageProfile 派生，不可跨租户引用 Profile。</summary>
    public string Bucket { get; private set; } = string.Empty;

    /// <summary>
    /// Canonical ObjectKey，由所选 StorageProfile 的 profileKeyPrefix 与 TenantId/ObjectId 派生：
    /// {profileKeyPrefix}tenants/{tenantId}/objects/{objectId}。
    /// </summary>
    public string ObjectKey { get; private set; } = string.Empty;

    /// <summary>
    /// 对象版本标识：Provider 返回的云版本号，或 Provider 不支持版本控制时由服务端生成的内部固定版本标识。
    /// 用于固定读取版本与不可变定位，不得与 <see cref="ETag"/> 或 <see cref="Sha256"/> 混用。
    /// </summary>
    public string ObjectVersionId { get; private set; } = string.Empty;

    public long ByteSize { get; private set; }

    /// <summary>
    /// 内容 SHA-256（64 位十六进制小写规范化存储）；这是对最终写入字节的唯一内容哈希证明。
    /// 不得使用 <see cref="ETag"/> 填充或替代本字段。
    /// </summary>
    public string Sha256 { get; private set; } = string.Empty;

    /// <summary>
    /// 传输层不透明 ETag（去引号规范化值，如单对象 MD5 或分片后缀值）。
    /// 仅用于传输一致性与条件请求（If-Match 等），<b>不是内容哈希证明，绝不等于 SHA-256，也不参与内容校验</b>。
    /// </summary>
    public string ETag { get; private set; } = string.Empty;

    public StorageEncryptionMode EncryptionMode { get; private set; }

    /// <summary>加密密钥标识/引用（KMS Key ARN/ID、alias 或本地等价密钥引用）；严禁原始密钥材料。</summary>
    public string EncryptionKeyId { get; private set; } = string.Empty;

    /// <summary>加密算法版本标识（如 AES-256-GCM:v1）；用于后续轮换与兼容判定。</summary>
    public string EncryptionAlgVersion { get; private set; } = string.Empty;

    /// <summary>信封 AES-GCM nonce（仅 EnvelopeAesGcm 必填；SseKms 时为 null）；非密钥明文。</summary>
    public string? Nonce { get; private set; }

    /// <summary>信封 AES-GCM 认证 tag（仅 EnvelopeAesGcm 必填；SseKms 时为 null）；非密钥明文。</summary>
    public string? Tag { get; private set; }

    /// <summary>元数据创建时间（UTC、微秒精度截断，与 PostgreSQL timestamptz 存储精度一致）。</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// 由 <see cref="Sha256"/> 派生的 RFC 9530 Digest Base64 值；是只读派生值，不独立持久化，
    /// 与 <see cref="ETag"/> 无任何推导关系。
    /// </summary>
    public string ContentSha256Base64 => Convert.ToBase64String(Convert.FromHexString(Sha256));

    private static string ValidateObjectVersionId(string? objectVersionId)
    {
        if (string.IsNullOrEmpty(objectVersionId) || !ObjectVersionIdRegex.IsMatch(objectVersionId))
        {
            throw new ArgumentException(
                "ObjectVersionId 必须为 1–1024 个可见 ASCII 字符（不可为空或含空白/控制字符）。",
                nameof(objectVersionId));
        }

        return objectVersionId;
    }

    private static string NormalizeSha256(string? sha256)
    {
        if (string.IsNullOrEmpty(sha256) || sha256.Length != Sha256HexLength || !sha256.All(Uri.IsHexDigit))
        {
            throw new ArgumentException(
                $"Sha256 必须为 {Sha256HexLength} 位十六进制字符串；ETag 值不得用作内容哈希。",
                nameof(sha256));
        }

        return sha256.ToLowerInvariant();
    }

    private static string ValidateETag(string? eTag)
    {
        if (string.IsNullOrEmpty(eTag) || !ETagRegex.IsMatch(eTag))
        {
            throw new ArgumentException(
                "ETag 必须为 1–256 个不含双引号、空白或控制字符的可打印 ASCII 字符；ETag 仅作传输/条件请求参考。",
                nameof(eTag));
        }

        return eTag;
    }

    private static string ValidateEncryptionKeyId(string? encryptionKeyId)
    {
        if (string.IsNullOrWhiteSpace(encryptionKeyId))
        {
            throw new ArgumentException(
                "EncryptionKeyId 必须为 AWS KMS key/alias ARN、alias/<name> 或 local-kek://<name> 引用（不得为原始密钥材料）。",
                nameof(encryptionKeyId));
        }

        try
        {
            return StorageProfile.ValidateEncryptionKeyRef(encryptionKeyId, nameof(encryptionKeyId));
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException(
                "EncryptionKeyId 必须为 AWS KMS key/alias ARN、alias/<name> 或 local-kek://<name> 引用（不得为原始密钥材料）。",
                nameof(encryptionKeyId),
                exception);
        }
    }

    private static string ValidateEncryptionAlgVersion(string? encryptionAlgVersion)
    {
        if (string.IsNullOrEmpty(encryptionAlgVersion) || !EncryptionAlgVersionRegex.IsMatch(encryptionAlgVersion))
        {
            throw new ArgumentException(
                "EncryptionAlgVersion 必须为 1–64 位算法版本标识（字母数字及点/下划线/冒号/斜杠/连字符）。",
                nameof(encryptionAlgVersion));
        }

        return encryptionAlgVersion;
    }

    private static void ValidateEnvelopeFields(
        StorageEncryptionMode encryptionMode, string encryptionAlgVersion, string? nonce, string? tag)
    {
        if (encryptionMode == StorageEncryptionMode.EnvelopeAesGcm)
        {
            if (!string.Equals(encryptionAlgVersion, EnvelopeAesGcmAlgVersion, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"EnvelopeAesGcm 的 EncryptionAlgVersion 必须为 {EnvelopeAesGcmAlgVersion}。",
                    "encryptionAlgVersion");
            }

            if (nonce is null || tag is null)
            {
                throw new ArgumentException("EnvelopeAesGcm 必须同时提供 Nonce 与 Tag。", nameof(nonce));
            }

            ValidateCanonicalBase64Field(nonce, EnvelopeNonceRegex, EnvelopeNonceByteLength, nameof(nonce));
            ValidateCanonicalBase64Field(tag, EnvelopeTagRegex, EnvelopeTagByteLength, nameof(tag));
        }
        else if (nonce is not null || tag is not null)
        {
            throw new ArgumentException("SseKms 不应记录信封 Nonce/Tag。", nameof(nonce));
        }
    }

    private static void ValidateCanonicalBase64Field(
        string value, Regex canonicalRegex, int expectedByteLength, string paramName)
    {
        if (!canonicalRegex.IsMatch(value))
        {
            throw new ArgumentException(
                $"Nonce/Tag 必须为标准 Base64（+ / 字母表、无空白）且编码长度精确匹配 " +
                $"nonce {EnvelopeNonceByteLength} 字节（16 字符）/ tag {EnvelopeTagByteLength} 字节（22 字符 + '=='）。",
                paramName);
        }

        var buffer = new byte[EnvelopeFieldMaxLength];
        if (!Convert.TryFromBase64String(value, buffer, out var written) || written != expectedByteLength)
        {
            throw new ArgumentException(
                $"Nonce/Tag 解码后必须精确为 {expectedByteLength} 字节。",
                paramName);
        }

        if (!string.Equals(Convert.ToBase64String(buffer.AsSpan(0, written)), value, StringComparison.Ordinal))
        {
            throw new ArgumentException("Nonce/Tag 必须为规范（canonical）Base64 编码，尾部填充位必须为零。", paramName);
        }
    }

    private static DateTimeOffset NormalizeCreatedAt(DateTimeOffset createdAt)
    {
        if (createdAt == default)
        {
            throw new ArgumentException("CreatedAt 不能为默认空值。", nameof(createdAt));
        }

        var utc = createdAt.ToUniversalTime();
        var ticks = utc.UtcTicks - (utc.UtcTicks % 10);
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }
}
