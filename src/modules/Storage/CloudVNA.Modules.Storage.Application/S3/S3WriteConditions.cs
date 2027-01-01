using System.Text.RegularExpressions;

namespace CloudVNA.Modules.Storage.Application.S3;

/// <summary>
/// S3 条件写约束（If-Match / If-None-Match）。条件值仅允许通配符 "*" 或去引号规范 ETag，
/// 用于写一次（If-None-Match: *）与乐观并发（If-Match: ETag）保护；不得同时指定两种条件。
/// </summary>
public sealed class S3WriteConditions
{
    public const string AnyETag = "*";

    private static readonly Regex ETagRegex = new(
        @"^[\x21\x23-\x7E]{1,256}\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private S3WriteConditions(string? ifMatch, string? ifNoneMatch)
    {
        IfMatch = ifMatch;
        IfNoneMatch = ifNoneMatch;
    }

    /// <summary>写一次保护：仅当目标 Key 不存在时创建，已存在则服务端返回 412/409 冲突。</summary>
    public static S3WriteConditions WriteOnce { get; } = new(null, AnyETag);

    /// <summary>按去引号规范 ETag 进行乐观并发条件写（If-Match）。</summary>
    public static S3WriteConditions IfMatchETag(string etag)
    {
        var normalized = Normalize(etag, nameof(etag));
        if (string.Equals(normalized, AnyETag, StringComparison.Ordinal))
        {
            throw new ArgumentException("If-Match 必须为规范 ETag，不能使用通配符 *。", nameof(etag));
        }

        return new S3WriteConditions(normalized, null);
    }

    /// <summary>按去引号规范 ETag 要求目标 Key 当前版本不匹配（If-None-Match）。</summary>
    public static S3WriteConditions IfNoneMatchETag(string etag)
    {
        var normalized = Normalize(etag, nameof(etag));
        return new S3WriteConditions(null, normalized);
    }

    /// <summary>If-Match 条件（去引号规范 ETag），无则为 null。</summary>
    public string? IfMatch { get; }

    /// <summary>If-None-Match 条件（"*" 或去引号规范 ETag），无则为 null。</summary>
    public string? IfNoneMatch { get; }

    private static string Normalize(string? value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("条件 ETag 不能为空。", paramName);
        }

        var trimmed = value.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            trimmed = trimmed[1..^1];
        }

        if (string.Equals(trimmed, AnyETag, StringComparison.Ordinal))
        {
            return AnyETag;
        }

        if (!ETagRegex.IsMatch(trimmed))
        {
            throw new ArgumentException("条件 ETag 必须为 1–256 个不含双引号、空白或控制字符的可打印 ASCII 字符。", paramName);
        }

        return trimmed;
    }
}
