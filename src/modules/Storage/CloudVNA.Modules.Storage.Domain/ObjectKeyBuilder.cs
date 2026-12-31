using System.Text;
using System.Text.RegularExpressions;

namespace CloudVNA.Modules.Storage.Domain;

/// <summary>ObjectKey 守卫与 profileKeyPrefix 配置错误码；供上层映射明确错误响应。</summary>
public static class ObjectKeyErrorCodes
{
    public const string PrefixInvalid = "OBJECT_KEY_PREFIX_INVALID";
    public const string InvalidFormat = "OBJECT_KEY_INVALID_FORMAT";
    public const string OutOfProfile = "OBJECT_KEY_OUT_OF_PROFILE";
    public const string TenantMismatch = "OBJECT_KEY_TENANT_MISMATCH";
}

/// <summary>ObjectKey 越界或前缀配置非法异常；携带稳定错误码与参数名，消息不包含原始 PHI。</summary>
public sealed class ObjectKeyGuardException : ArgumentException
{
    public ObjectKeyGuardException(
        string errorCode,
        string message,
        string? paramName = null,
        Exception? innerException = null)
        : base(message, paramName, innerException)
    {
        ErrorCode = errorCode;
    }

    public string ErrorCode { get; }
}

/// <summary>
/// 绑定了 TenantId 与 profileKeyPrefix 的内部 ObjectKey 构建器/越界守卫。
/// 只生成受控公式路径；对外部显式传入的完整 key 做严格规范形式与归属校验，非法输入 100% 拒绝且不静默改写。
/// </summary>
public sealed class ObjectKeyBuilder
{
    private static readonly Regex CanonicalKeyRegex = new(
        @"^(?<prefix>(?:[A-Za-z0-9_-]+/)*)tenants/(?<tenant>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})/objects/(?<object>[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public ObjectKeyBuilder(Guid tenantId, string? profileKeyPrefix)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId 不能为空。", nameof(tenantId));
        }

        try
        {
            ProfileKeyPrefix = ObjectKeyRules.NormalizeProfileKeyPrefix(profileKeyPrefix);
        }
        catch (ArgumentException exception)
        {
            throw new ObjectKeyGuardException(
                ObjectKeyErrorCodes.PrefixInvalid,
                $"profileKeyPrefix 配置非法：{exception.Message}",
                nameof(profileKeyPrefix),
                exception);
        }

        TenantId = tenantId;
    }

    public Guid TenantId { get; }

    /// <summary>已经过规范化且与 PRD §7.2 前缀规则一致的 profileKeyPrefix（空串或带单个尾 /）。</summary>
    public string ProfileKeyPrefix { get; }

    /// <summary>服务端以本 Profile 前缀与 TenantId 派生 Canonical ObjectKey；不接受外部对象路径。</summary>
    public string Build(Guid objectId) => ObjectKeyRules.Build(TenantId, objectId, ProfileKeyPrefix);

    /// <summary>
    /// 校验外部传入的完整 ObjectKey 必须严格等于本 Builder 可生成的规范形式：
    /// 前缀完全一致、租户一致、UUID 为小写 D 规范格式、无穿越/双斜杠/非法字符；不满足则抛带错误码的异常。
    /// </summary>
    public string EnsureWithinProfile(string? objectKey)
    {
        if (string.IsNullOrEmpty(objectKey))
        {
            throw Guard(ObjectKeyErrorCodes.InvalidFormat, "ObjectKey 不能为空。", nameof(objectKey));
        }

        if (Encoding.UTF8.GetByteCount(objectKey) > ObjectKeyRules.MaxObjectKeyBytes)
        {
            throw Guard(ObjectKeyErrorCodes.InvalidFormat, "ObjectKey 超过 256 字节上限。", nameof(objectKey));
        }

        if (objectKey[0] == '/' || objectKey[^1] == '/'
            || objectKey.Contains("..", StringComparison.Ordinal)
            || objectKey.Contains("//", StringComparison.Ordinal)
            || objectKey.Contains('\\')
            || objectKey.Any(c => c > 0x7F || char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            throw Guard(
                ObjectKeyErrorCodes.InvalidFormat,
                "ObjectKey 含路径穿越、双斜杠、前导/尾随斜杠、反斜杠、空白、控制字符或非 ASCII 字符。",
                nameof(objectKey));
        }

        var match = CanonicalKeyRegex.Match(objectKey);
        if (!match.Success)
        {
            throw Guard(ObjectKeyErrorCodes.InvalidFormat, "ObjectKey 不符合 Canonical 结构或规范 UUID 格式。", nameof(objectKey));
        }

        if (!string.Equals(match.Groups["prefix"].Value, ProfileKeyPrefix, StringComparison.Ordinal))
        {
            throw Guard(ObjectKeyErrorCodes.OutOfProfile, "ObjectKey 不在当前 StorageProfile 的 profileKeyPrefix 下。", nameof(objectKey));
        }

        var expectedTenant = TenantId.ToString("D");
        if (!string.Equals(match.Groups["tenant"].Value, expectedTenant, StringComparison.Ordinal))
        {
            throw Guard(ObjectKeyErrorCodes.TenantMismatch, "ObjectKey 的租户段与当前租户不一致。", nameof(objectKey));
        }

        if (!Guid.TryParseExact(match.Groups["object"].Value, "D", out var objectId) || objectId == Guid.Empty)
        {
            throw Guard(ObjectKeyErrorCodes.InvalidFormat, "ObjectKey 的 objectId 非法或为空 UUID。", nameof(objectKey));
        }

        return objectKey;
    }

    private static ObjectKeyGuardException Guard(string errorCode, string message, string paramName) =>
        new(errorCode, message, paramName);
}
