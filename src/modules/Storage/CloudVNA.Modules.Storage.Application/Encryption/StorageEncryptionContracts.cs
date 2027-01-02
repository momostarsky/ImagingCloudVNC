using System.Text.RegularExpressions;
using CloudVNA.Modules.Storage.Domain;

namespace CloudVNA.Modules.Storage.Application.Encryption;

/// <summary>Profile 密钥引用的解析后类型；不含任何明文密钥材料。</summary>
public enum StorageEncryptionKeyKind
{
    AwsKmsKey = 0,
    AwsKmsAlias = 1,
    LocalKek = 2,
}

/// <summary>已解析的 Profile 密钥引用；加密模式与引用类型必须一致，否则 fail-closed。</summary>
public sealed record StorageEncryptionKeyReference
{
    public const int MaxKeyIdLength = 512;

    public StorageEncryptionKeyReference(StorageEncryptionMode mode, StorageEncryptionKeyKind kind, string keyId)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentException("加密模式非法。", nameof(mode));
        if (!Enum.IsDefined(kind)) throw new ArgumentException("密钥引用类型非法。", nameof(kind));
        if (string.IsNullOrWhiteSpace(keyId) || keyId.Length > MaxKeyIdLength || keyId.Any(char.IsControl))
            throw new ArgumentException("KeyId 必须是已校验的非空引用。", nameof(keyId));
        if (mode == StorageEncryptionMode.SseKms && kind == StorageEncryptionKeyKind.LocalKek)
            throw new ArgumentException("SSE-KMS 不接受 local-kek 引用。", nameof(kind));
        Mode = mode;
        Kind = kind;
        KeyId = keyId;
    }
    public StorageEncryptionMode Mode { get; }
    public StorageEncryptionKeyKind Kind { get; }
    /// <summary>KMS ARN/alias 或 local-kek:// 引用；严禁保存或记录明文密钥。</summary>
    public string KeyId { get; }
    public bool IsKmsBacked => Kind is StorageEncryptionKeyKind.AwsKmsKey or StorageEncryptionKeyKind.AwsKmsAlias;
}

/// <summary>加密配置缺失或不合法；调用方必须 fail-closed，不得回退明文或未认证加密。</summary>
public sealed class StorageEncryptionConfigurationException : Exception
{
    public const string KeyNotConfigured = "STORAGE_ENCRYPTION_KEY_NOT_CONFIGURED";
    public const string ModeInvalid = "STORAGE_ENCRYPTION_MODE_INVALID";
    public const string KeyInvalid = "STORAGE_ENCRYPTION_KEY_INVALID";
    public const string KeyModeMismatch = "STORAGE_ENCRYPTION_KEY_MODE_MISMATCH";
    public StorageEncryptionConfigurationException(string errorCode, string message) : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}

/// <summary>AEAD 认证失败（密文被篡改或 AAD/密钥不匹配）；不得向调用方返回任何明文。</summary>
public sealed class StorageEncryptionIntegrityException : Exception
{
    public StorageEncryptionIntegrityException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}

/// <summary>把 StorageProfile 的加密模式与密钥引用解析为强类型 KMS/KEK 引用；缺失或不一致均 fail-closed。</summary>
public static class StorageEncryptionKeyResolver
{
    private static readonly Regex KmsKeyArnRegex = new(
        @"^arn:aws:kms:[a-z0-9-]+:[0-9]{12}:key/[0-9a-fA-F-]{36}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex KmsAliasRegex = new(
        @"^(?:arn:aws:kms:[a-z0-9-]+:[0-9]{12}:alias/[A-Za-z0-9/_-]{1,128}|alias/[A-Za-z0-9/_-]{1,128})\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex LocalKekRegex = new(
        @"^local-kek://[A-Za-z0-9._-]{1,128}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public static StorageEncryptionKeyReference Resolve(StorageProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Parse(profile.EncryptionMode, profile.EncryptionKeyRef);
    }

    public static StorageEncryptionKeyReference Parse(StorageEncryptionMode mode, string? encryptionKeyRef)
    {
        if (!Enum.IsDefined(mode))
            throw Config(StorageEncryptionConfigurationException.ModeInvalid, "加密模式未定义，拒绝进入加密路径。");
        if (string.IsNullOrWhiteSpace(encryptionKeyRef))
            throw Config(StorageEncryptionConfigurationException.KeyNotConfigured, "Profile 未配置加密密钥引用，拒绝降级明文。");
        if (encryptionKeyRef.Length > StorageEncryptionKeyReference.MaxKeyIdLength
            || encryptionKeyRef.Any(char.IsControl)
            || !string.Equals(encryptionKeyRef, encryptionKeyRef.Trim(), StringComparison.Ordinal))
            throw Config(StorageEncryptionConfigurationException.KeyInvalid, "加密密钥引用格式非法。");

        var kind = KmsKeyArnRegex.IsMatch(encryptionKeyRef) ? StorageEncryptionKeyKind.AwsKmsKey
            : KmsAliasRegex.IsMatch(encryptionKeyRef) ? StorageEncryptionKeyKind.AwsKmsAlias
            : LocalKekRegex.IsMatch(encryptionKeyRef) ? StorageEncryptionKeyKind.LocalKek
            : throw Config(
                StorageEncryptionConfigurationException.KeyInvalid,
                "加密密钥引用必须是 KMS ARN/alias 或 local-kek:// 引用，不能是明文密钥。");

        if (mode == StorageEncryptionMode.SseKms && kind == StorageEncryptionKeyKind.LocalKek)
            throw Config(
                StorageEncryptionConfigurationException.KeyModeMismatch,
                "SSE-KMS 模式需要 KMS key/alias，local-kek 引用不兼容。");

        return new StorageEncryptionKeyReference(mode, kind, encryptionKeyRef);
    }

    private static StorageEncryptionConfigurationException Config(string errorCode, string message) => new(errorCode, message);
}
