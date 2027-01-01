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

    private static readonly Regex ETagRegex = new(
        @"^[\x21\x23-\x7E]{1,256}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ObjectVersionIdRegex = new(
        @"^[\x21-\x7E]{1,1024}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EncryptionKeyIdRegex = new(
        @"^[A-Za-z0-9][A-Za-z0-9._:/+\-]{0,511}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EncryptionAlgVersionRegex = new(
        @"^[A-Za-z0-9][A-Za-z0-9._:/\-]{0,63}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex EnvelopeFieldRegex = new(
        @"^[A-Za-z0-9+/_=\-]{1,256}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private StorageObject()
    {
    }

    private StorageObject(
        Guid tenantId,
        Guid id,
        Guid storageProfileId,
        string bucket,
        string objectKey,
        string objectVersionId,
        long byteSize,
        string sha256,
        string eTag,
        StorageEncryptionMode encryptionMode,
        string encryptionKeyId,
        string encryptionAlgVersion,
        string? nonce,
        string? tag,
        DateTimeOffset createdAt) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("StorageObjectId 不能为空。", nameof(id));
        if (storageProfileId == Guid.Empty) throw new ArgumentException("StorageProfileId 不能为空。", nameof(storageProfileId));
        if (byteSize < 0) throw new ArgumentOutOfRangeException(nameof(byteSize), "ByteSize 不能为负数。");
        if (!Enum.IsDefined(encryptionMode)) throw new ArgumentException("加密模式非法。", nameof(encryptionMode));

        var normalizedNonce = NormalizeEnvelopeField(nonce, nameof(nonce));
        var normalizedTag = NormalizeEnvelopeField(tag, nameof(tag));
        ValidateEnvelopeFields(encryptionMode, normalizedNonce, normalizedTag);

        Id = id;
        StorageProfileId = storageProfileId;
        Bucket = StorageProfile.ValidateBucketName(bucket);
        ObjectKey = ValidateObjectKey(tenantId, id, objectKey);
        ObjectVersionId = ValidateObjectVersionId(objectVersionId);
        ByteSize = byteSize;
        Sha256 = NormalizeSha256(sha256);
        ETag = ValidateETag(eTag);
        EncryptionMode = encryptionMode;
        EncryptionKeyId = ValidateEncryptionKeyId(encryptionKeyId);
        EncryptionAlgVersion = ValidateEncryptionAlgVersion(encryptionAlgVersion);
        Nonce = normalizedNonce;
        Tag = normalizedTag;
        CreatedAt = NormalizeCreatedAt(createdAt);
    }

    public static StorageObject Create(
        Guid tenantId,
        Guid id,
        Guid storageProfileId,
        string bucket,
        string objectKey,
        string objectVersionId,
        long byteSize,
        string sha256,
        string eTag,
        StorageEncryptionMode encryptionMode,
        string encryptionKeyId,
        string encryptionAlgVersion,
        string? nonce,
        string? tag,
        DateTimeOffset createdAt) =>
        new(tenantId, id, storageProfileId, bucket, objectKey, objectVersionId, byteSize, sha256, eTag,
            encryptionMode, encryptionKeyId, encryptionAlgVersion, nonce, tag, createdAt);

    public Guid Id { get; private set; }

    public Guid StorageProfileId { get; private set; }

    /// <summary>对象所在 BYOS Bucket；与 StorageProfile 同租户归属，不可跨租户引用 Profile。</summary>
    public string Bucket { get; private set; } = string.Empty;

    /// <summary>Canonical ObjectKey，必须以 tenants/{tenantId}/objects/{objectId} 规范结尾。</summary>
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

    private static string ValidateObjectKey(Guid tenantId, Guid objectId, string? objectKey)
    {
        if (string.IsNullOrEmpty(objectKey))
        {
            throw new ArgumentException("ObjectKey 不能为空。", nameof(objectKey));
        }

        var suffix = $"tenants/{ObjectKeyRules.NormalizeTenantId(tenantId)}/objects/{ObjectKeyRules.NormalizeObjectId(objectId)}";
        string prefix;
        if (string.Equals(objectKey, suffix, StringComparison.Ordinal))
        {
            prefix = string.Empty;
        }
        else if (objectKey.EndsWith("/" + suffix, StringComparison.Ordinal))
        {
            prefix = objectKey[..^suffix.Length];
        }
        else
        {
            throw new ArgumentException(
                "ObjectKey 必须符合 {profileKeyPrefix}tenants/{tenantId}/objects/{objectId} 规范形式。",
                nameof(objectKey));
        }

        try
        {
            return new ObjectKeyBuilder(tenantId, prefix).EnsureWithinProfile(objectKey);
        }
        catch (ObjectKeyGuardException exception)
        {
            throw new ObjectKeyGuardException(exception.ErrorCode, exception.Message, nameof(objectKey), exception);
        }
    }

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
        if (string.IsNullOrEmpty(encryptionKeyId) || !EncryptionKeyIdRegex.IsMatch(encryptionKeyId))
        {
            throw new ArgumentException(
                "EncryptionKeyId 必须为 1–512 位密钥标识/引用字符（不得含空白、控制字符或原始密钥材料）。",
                nameof(encryptionKeyId));
        }

        return encryptionKeyId;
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

    private static string? NormalizeEnvelopeField(string? value, string paramName)
    {
        if (value is null)
        {
            return null;
        }

        if (string.IsNullOrEmpty(value) || !EnvelopeFieldRegex.IsMatch(value))
        {
            throw new ArgumentException(
                "Nonce/Tag 必须为 1–256 位 Base64/Base64Url/Hex 字符，或按加密模式为 null。",
                paramName);
        }

        return value;
    }

    private static void ValidateEnvelopeFields(StorageEncryptionMode encryptionMode, string? nonce, string? tag)
    {
        if (encryptionMode == StorageEncryptionMode.EnvelopeAesGcm)
        {
            if (nonce is null || tag is null)
            {
                throw new ArgumentException("EnvelopeAesGcm 必须同时提供 Nonce 与 Tag。", nameof(nonce));
            }
        }
        else if (nonce is not null || tag is not null)
        {
            throw new ArgumentException("SseKms 不应记录信封 Nonce/Tag。", nameof(nonce));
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
