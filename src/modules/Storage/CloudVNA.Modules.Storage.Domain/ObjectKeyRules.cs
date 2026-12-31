using System.Globalization;
using System.Text;

namespace CloudVNA.Modules.Storage.Domain;

/// <summary>
/// Canonical ObjectKey 纯函数规则：拒绝歧义输入而不静默改写，统一输出规范前缀与 UUID 小写 D 格式。
/// 公式：{profileKeyPrefix}tenants/{tenantId}/objects/{objectId}。
/// </summary>
public static class ObjectKeyRules
{
    public const int MaxProfileKeyPrefixLength = 128;
    public const int MaxObjectKeyBytes = 256;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>校验并返回规范 profileKeyPrefix：空串或以单个 / 结尾、字母数字起始、仅字母数字/_/-//、≤128 字符。</summary>
    public static string NormalizeProfileKeyPrefix(string? keyPrefix)
    {
        if (keyPrefix is null)
        {
            throw new ArgumentException("KeyPrefix 不能为 null；无前缀时使用空字符串。", nameof(keyPrefix));
        }

        if (keyPrefix.Length == 0)
        {
            return string.Empty;
        }

        if (keyPrefix.Length > MaxProfileKeyPrefixLength)
        {
            throw new ArgumentException("KeyPrefix 长度不得超过 128 字符。", nameof(keyPrefix));
        }

        if (keyPrefix[0] == '/' || keyPrefix[^1] != '/'
            || keyPrefix.Contains("..", StringComparison.Ordinal)
            || keyPrefix.Contains("//", StringComparison.Ordinal)
            || keyPrefix.Contains('\\'))
        {
            throw new ArgumentException(
                "KeyPrefix 必须为空或以单个 / 结尾，且不得含 ..、//、前导 / 或反斜杠。",
                nameof(keyPrefix));
        }

        if (!char.IsAsciiLetterOrDigit(keyPrefix[0]))
        {
            throw new ArgumentException("KeyPrefix 必须以 ASCII 字母或数字起始。", nameof(keyPrefix));
        }

        foreach (var c in keyPrefix)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '/' or '_' or '-'))
            {
                throw new ArgumentException("KeyPrefix 只允许 ASCII 字母、数字、/、_、-，不得含空白或控制字符。", nameof(keyPrefix));
            }
        }

        return keyPrefix;
    }

    public static string NormalizeTenantId(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId 不能为空。", nameof(tenantId));
        }

        return tenantId.ToString("D", CultureInfo.InvariantCulture);
    }

    public static string NormalizeObjectId(Guid objectId)
    {
        if (objectId == Guid.Empty)
        {
            throw new ArgumentException("ObjectId 不能为空。", nameof(objectId));
        }

        return objectId.ToString("D", CultureInfo.InvariantCulture);
    }

    /// <summary>解析 UUID 等价文本形式（D/N/B/P、大小写），返回规范化小写 D 格式。</summary>
    public static string NormalizeIdentifier(string? value, string paramName)
    {
        return ParseIdentifier(value, paramName).ToString("D", CultureInfo.InvariantCulture);
    }

    public static Guid ParseIdentifier(string? value, string paramName)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new ArgumentException("UUID 标识不能为空。", paramName);
        }

        if (value.Any(char.IsWhiteSpace) || value.Any(char.IsControl))
        {
            throw new ArgumentException("UUID 标识不得包含空白或控制字符。", paramName);
        }

        var parsed = Guid.Empty;
        var valid = Guid.TryParseExact(value, "D", out parsed)
            || Guid.TryParseExact(value, "N", out parsed)
            || Guid.TryParseExact(value, "B", out parsed)
            || Guid.TryParseExact(value, "P", out parsed);
        if (!valid || parsed == Guid.Empty)
        {
            throw new ArgumentException("UUID 标识格式非法或为空 UUID。", paramName);
        }

        return parsed;
    }

    public static string Build(Guid tenantId, Guid objectId, string? profileKeyPrefix = "")
    {
        var prefix = NormalizeProfileKeyPrefix(profileKeyPrefix);
        var key = $"{prefix}tenants/{NormalizeTenantId(tenantId)}/objects/{NormalizeObjectId(objectId)}";
        if (StrictUtf8.GetByteCount(key) > MaxObjectKeyBytes)
        {
            throw new ArgumentException($"Canonical ObjectKey 不得超过 {MaxObjectKeyBytes} 字节。", nameof(profileKeyPrefix));
        }

        return key;
    }

    public static string Build(string? tenantId, string? objectId, string? profileKeyPrefix = "")
    {
        return Build(
            ParseIdentifier(tenantId, nameof(tenantId)),
            ParseIdentifier(objectId, nameof(objectId)),
            profileKeyPrefix);
    }
}
