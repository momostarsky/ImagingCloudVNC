using System.Text.RegularExpressions;
using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Modules.Storage.Domain;

/// <summary>
/// 租户专属 BYOS 存储配置。只保存凭据/密钥引用，不提供任何明文密钥、口令或 Token 字段。
/// </summary>
public sealed class StorageProfile : TenantScopedEntity
{
    private const int NameMaxLength = 128;
    private const int EndpointMaxLength = 2048;
    private const int RegionMaxLength = 64;
    private const int KeyPrefixMaxLength = 128;
    private const int SecretRefMaxLength = 512;

    private static readonly Regex RegionRegex = new(
        @"^[a-z0-9](?:[a-z0-9-]{0,62}[a-z0-9])?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex BucketRegex = new(
        @"^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex IpV4Regex = new(
        @"^(?:\d{1,3}\.){3}\d{1,3}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex KmsKeyRegex = new(
        @"^(?:arn:aws:kms:[a-z0-9-]+:[0-9]{12}:(?:key/[0-9a-fA-F-]{36}|alias/[A-Za-z0-9/_-]{1,128})|alias/[A-Za-z0-9/_-]{1,128})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex LocalKekRegex = new(
        @"^local-kek://[A-Za-z0-9._-]{1,128}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private StorageProfile()
    {
    }

    private StorageProfile(
        Guid tenantId, Guid id, string name, StorageProviderType providerType, string endpoint,
        string region, string bucketName, string keyPrefix, string credentialSecretRef,
        StorageEncryptionMode encryptionMode, string encryptionKeyRef, bool defaultForNewObjects,
        bool readEnabled, bool writeEnabled, StorageLifecycleClass lifecycleClass,
        long? capacityLimitBytes, long? objectCountLimit) : base(tenantId)
    {
        if (id == Guid.Empty) throw new ArgumentException("StorageProfileId 不能为空。", nameof(id));
        if (providerType != StorageProviderType.S3)
            throw new ArgumentException("V1.0 仅支持 S3 Provider；AzureBlob/Gcs 为预留值。", nameof(providerType));
        if (!Enum.IsDefined(encryptionMode)) throw new ArgumentException("加密模式非法。", nameof(encryptionMode));
        if (!Enum.IsDefined(lifecycleClass)) throw new ArgumentException("LifecycleClass 非法。", nameof(lifecycleClass));
        if (capacityLimitBytes is <= 0) throw new ArgumentException("容量上限必须大于 0 或为 null。", nameof(capacityLimitBytes));
        if (objectCountLimit is <= 0) throw new ArgumentException("对象数上限必须大于 0 或为 null。", nameof(objectCountLimit));
        if (!readEnabled && !writeEnabled) throw new ArgumentException("Active Profile 至少启用读或写之一。", nameof(readEnabled));
        if (defaultForNewObjects && !writeEnabled) throw new ArgumentException("默认写入 Profile 必须启用写入。", nameof(defaultForNewObjects));

        Id = id;
        Name = NormalizeName(name);
        ProviderType = providerType;
        Endpoint = NormalizeEndpoint(endpoint);
        Region = NormalizeRegion(region);
        BucketName = ValidateBucketName(bucketName);
        KeyPrefix = ValidateKeyPrefix(keyPrefix);
        CredentialSecretRef = ValidateCredentialSecretRef(credentialSecretRef);
        EncryptionMode = encryptionMode;
        EncryptionKeyRef = ValidateEncryptionKeyRef(encryptionKeyRef);
        DefaultForNewObjects = defaultForNewObjects;
        ReadEnabled = readEnabled;
        WriteEnabled = writeEnabled;
        LifecycleClass = lifecycleClass;
        CapacityLimitBytes = capacityLimitBytes;
        ObjectCountLimit = objectCountLimit;
        Status = StorageProfileStatus.Active;
    }

    public static StorageProfile Create(
        Guid tenantId, Guid id, string name, StorageProviderType providerType, string endpoint,
        string region, string bucketName, string keyPrefix, string credentialSecretRef,
        StorageEncryptionMode encryptionMode, string encryptionKeyRef, bool defaultForNewObjects,
        bool readEnabled, bool writeEnabled, StorageLifecycleClass lifecycleClass,
        long? capacityLimitBytes = null, long? objectCountLimit = null) =>
        new(tenantId, id, name, providerType, endpoint, region, bucketName, keyPrefix,
            credentialSecretRef, encryptionMode, encryptionKeyRef, defaultForNewObjects,
            readEnabled, writeEnabled, lifecycleClass, capacityLimitBytes, objectCountLimit);

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public StorageProviderType ProviderType { get; private set; }
    public string Endpoint { get; private set; } = string.Empty;
    public string Region { get; private set; } = string.Empty;
    public string BucketName { get; private set; } = string.Empty;
    public string KeyPrefix { get; private set; } = string.Empty;

    /// <summary>外部 Secret Store/Vault 引用；严禁明文凭据。</summary>
    public string CredentialSecretRef { get; private set; } = string.Empty;

    public StorageEncryptionMode EncryptionMode { get; private set; }

    /// <summary>KMS Key/别名或本地等价密钥引用；严禁原始密钥材料。</summary>
    public string EncryptionKeyRef { get; private set; } = string.Empty;

    public bool DefaultForNewObjects { get; private set; }
    public bool ReadEnabled { get; private set; }
    public bool WriteEnabled { get; private set; }
    public StorageLifecycleClass LifecycleClass { get; private set; }
    public StorageProfileStatus Status { get; private set; }
    public long? CapacityLimitBytes { get; private set; }
    public long? ObjectCountLimit { get; private set; }

    private static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name 不能为空。", nameof(name));
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength || trimmed.Any(char.IsControl))
            throw new ArgumentException("Name 长度不得超过 128 且不得包含控制字符。", nameof(name));
        return trimmed;
    }

    private static string NormalizeEndpoint(string endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || endpoint.Length > EndpointMaxLength)
            throw new ArgumentException("Endpoint 不能为空且长度不得超过 2048。", nameof(endpoint));
        if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri)
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || (uri.AbsolutePath != "/" && uri.AbsolutePath.Length != 0))
            throw new ArgumentException("Endpoint 必须是绝对 URI，且不得含用户信息、查询串、片段或路径。", nameof(endpoint));
        var isHttps = uri.Scheme == Uri.UriSchemeHttps;
        var isLoopbackHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
        if (!isHttps && !isLoopbackHttp)
            throw new ArgumentException("Endpoint 必须使用 https；仅回环地址的本地等价环境允许 http。", nameof(endpoint));
        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static string NormalizeRegion(string region)
    {
        if (string.IsNullOrWhiteSpace(region) || region.Length > RegionMaxLength)
            throw new ArgumentException("Region 不能为空且长度不得超过 64。", nameof(region));
        var value = region.Trim();
        if (value.Length < 2 || !RegionRegex.IsMatch(value))
            throw new ArgumentException("Region 只能包含小写字母、数字与连字符，且首尾为字母数字。", nameof(region));
        return value;
    }

    private static string ValidateBucketName(string bucketName)
    {
        if (string.IsNullOrWhiteSpace(bucketName) || bucketName.Length < 3 || bucketName.Length > 63
            || !BucketRegex.IsMatch(bucketName) || bucketName.Contains("..", StringComparison.Ordinal)
            || IpV4Regex.IsMatch(bucketName))
            throw new ArgumentException("BucketName 不符合 S3 Bucket 命名规则。", nameof(bucketName));
        return bucketName;
    }

    private static string ValidateKeyPrefix(string keyPrefix)
    {
        if (keyPrefix is null) throw new ArgumentException("KeyPrefix 不能为 null；无前缀时使用空字符串。", nameof(keyPrefix));
        if (keyPrefix.Length == 0) return string.Empty;
        if (keyPrefix.Length > KeyPrefixMaxLength || keyPrefix[0] == '/' || keyPrefix[^1] != '/'
            || keyPrefix.Contains("..", StringComparison.Ordinal) || keyPrefix.Contains("//", StringComparison.Ordinal))
            throw new ArgumentException("KeyPrefix 必须为空或以单个 / 结尾，且不得含 ..、//、前导 / 或超长。", nameof(keyPrefix));
        if (!char.IsAsciiLetterOrDigit(keyPrefix[0]))
            throw new ArgumentException("KeyPrefix 必须以字母或数字起始。", nameof(keyPrefix));
        foreach (var c in keyPrefix)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-'))
                throw new ArgumentException("KeyPrefix 只允许字母、数字、/、_、-。", nameof(keyPrefix));
        return keyPrefix;
    }

    private static string ValidateCredentialSecretRef(string credentialSecretRef)
    {
        var value = RequireReference(credentialSecretRef, nameof(credentialSecretRef));
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("vault" or "secret" or "env") || string.IsNullOrEmpty(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException(
                "CredentialSecretRef 必须是 vault://、secret:// 或 env:// 引用，不可包含明文凭据或查询参数。",
                nameof(credentialSecretRef));
        return value;
    }

    private static string ValidateEncryptionKeyRef(string encryptionKeyRef)
    {
        var value = RequireReference(encryptionKeyRef, nameof(encryptionKeyRef));
        if (!KmsKeyRegex.IsMatch(value) && !LocalKekRegex.IsMatch(value))
            throw new ArgumentException(
                "EncryptionKeyRef 必须是 AWS KMS key/alias ARN、alias/<name> 或 local-kek://<name> 引用。",
                nameof(encryptionKeyRef));
        return value;
    }

    private static string RequireReference(string value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > SecretRefMaxLength || value.Any(char.IsControl))
            throw new ArgumentException($"{paramName} 不能为空、不得超过 512 字符且不得含控制字符。", paramName);
        return value.Trim();
    }
}
