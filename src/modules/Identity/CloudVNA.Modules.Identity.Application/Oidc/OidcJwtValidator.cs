using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CloudVNA.Modules.Identity.Application.Identity;

namespace CloudVNA.Modules.Identity.Application.Oidc;

public sealed class OidcValidationOptions
{
    public OidcValidationOptions(string issuer, string audience, TimeSpan? clockSkew = null)
    {
        if (string.IsNullOrWhiteSpace(issuer)) throw new ArgumentException("Issuer 不能为空。", nameof(issuer));
        if (string.IsNullOrWhiteSpace(audience)) throw new ArgumentException("Audience 不能为空。", nameof(audience));
        Issuer = issuer;
        Audience = audience;
        ClockSkew = clockSkew ?? TimeSpan.FromSeconds(30);
        if (ClockSkew < TimeSpan.Zero || ClockSkew > TimeSpan.FromMinutes(5))
            throw new ArgumentOutOfRangeException(nameof(clockSkew), "ClockSkew 必须在 0-5 分钟内。");
    }

    public string Issuer { get; }

    public string Audience { get; }

    public TimeSpan ClockSkew { get; }

    public IReadOnlySet<string> AllowedAlgorithms { get; } = new HashSet<string>(StringComparer.Ordinal) { "RS256", "ES256" };
}

/// <summary>验签公钥（仅公钥参数，不含任何私钥）；按 kid 精确查找。</summary>
public sealed record OidcSigningKey(string KeyId, string Algorithm, RSAParameters? RsaPublicParameters = null, ECParameters? EcPublicParameters = null)
{
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(KeyId)) throw new ArgumentException("KeyId 不能为空。", nameof(KeyId));
        if (Algorithm is not ("RS256" or "ES256"))
            throw new ArgumentException($"不支持的签名算法：{Algorithm}", nameof(Algorithm));
        if (Algorithm == "RS256" && RsaPublicParameters is null)
            throw new ArgumentException("RS256 需要 RSA 公钥参数。", nameof(RsaPublicParameters));
        if (Algorithm == "ES256" && EcPublicParameters is null)
            throw new ArgumentException("ES256 需要 ECDSA 公钥参数。", nameof(EcPublicParameters));
    }
}

public interface IOidcSigningKeyProvider
{
    bool TryGetKey(string keyId, out OidcSigningKey signingKey);
}

public sealed class StaticOidcSigningKeyProvider : IOidcSigningKeyProvider
{
    private readonly IReadOnlyDictionary<string, OidcSigningKey> _keys;

    public StaticOidcSigningKeyProvider(IEnumerable<OidcSigningKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var map = new Dictionary<string, OidcSigningKey>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            ArgumentNullException.ThrowIfNull(key);
            key.Validate();
            if (!map.TryAdd(key.KeyId, key))
                throw new ArgumentException($"重复的 kid：{key.KeyId}", nameof(keys));
        }

        _keys = map;
    }

    public bool TryGetKey(string keyId, out OidcSigningKey signingKey) =>
        _keys.TryGetValue(keyId, out signingKey!);
}

/// <summary>已验证的 OIDC 令牌声明（仅保留服务端校验所需字段，不保留原始令牌）。</summary>
public sealed record OidcTokenClaims(
    Guid UserId,
    string Subject,
    string Issuer,
    string Audience,
    string? JwtId,
    DateTimeOffset IssuedAt,
    DateTimeOffset NotBefore,
    DateTimeOffset ExpiresAt,
    string Algorithm,
    string KeyId);

/// <summary>
/// OIDC JWT 校验器：严格校验 issuer/audience/签名/exp/nbf/iat，拒绝 alg=none 与未知 kid；
/// 仅使用公钥验签，任何异常均转换为不含令牌内容的稳定错误码。
/// </summary>
public sealed class OidcJwtValidator
{
    private readonly OidcValidationOptions _options;
    private readonly IOidcSigningKeyProvider _keyProvider;

    public OidcJwtValidator(OidcValidationOptions options, IOidcSigningKeyProvider keyProvider)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _keyProvider = keyProvider ?? throw new ArgumentNullException(nameof(keyProvider));
    }

    public OidcTokenClaims Validate(string? token, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw Invalid("令牌为空。");
        var parts = token.Split('.');
        if (parts.Length != 3)
            throw Invalid("令牌不是合法紧凑 JWS。");

        string algorithm;
        string keyId;
        try
        {
            using var header = JsonDocument.Parse(Base64UrlDecode(parts[0]));
            if (header.RootElement.ValueKind != JsonValueKind.Object)
                throw Invalid("令牌头不是 JSON 对象。");
            algorithm = ReadRequiredString(header.RootElement, "alg");
            keyId = ReadRequiredString(header.RootElement, "kid");
            if (header.RootElement.TryGetProperty("crit", out _))
                throw Invalid("不支持 crit 扩展头。");
        }
        catch (IdentityAuthenticationException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Invalid("令牌头解析失败。");
        }

        if (!_options.AllowedAlgorithms.Contains(algorithm))
            throw Invalid($"不支持的签名算法：{algorithm}");
        if (!_keyProvider.TryGetKey(keyId, out var signingKey) || !string.Equals(signingKey.Algorithm, algorithm, StringComparison.Ordinal))
            throw Invalid("未知签名密钥或算法不匹配。");

        var signingInput = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        byte[] signature;
        try
        {
            signature = Base64UrlDecode(parts[2]);
        }
        catch (Exception)
        {
            throw Invalid("签名编码非法。");
        }

        if (!VerifySignature(signingKey, signingInput, signature))
            throw Invalid("签名校验失败。");

        string subject;
        string issuer;
        IReadOnlyList<string> audiences;
        string? jwtId;
        long exp;
        long? nbf;
        long? iat;
        try
        {
            using var payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
            if (payload.RootElement.ValueKind != JsonValueKind.Object)
                throw Invalid("令牌载荷不是 JSON 对象。");
            subject = ReadRequiredString(payload.RootElement, "sub");
            issuer = ReadRequiredString(payload.RootElement, "iss");
            audiences = ReadAudience(payload.RootElement);
            jwtId = payload.RootElement.TryGetProperty("jti", out var jtiElement)
                ? jtiElement.GetString()
                : null;
            exp = ReadRequiredUnixTime(payload.RootElement, "exp");
            nbf = payload.RootElement.TryGetProperty("nbf", out _) ? ReadRequiredUnixTime(payload.RootElement, "nbf") : null;
            iat = payload.RootElement.TryGetProperty("iat", out _) ? ReadRequiredUnixTime(payload.RootElement, "iat") : null;
        }
        catch (IdentityAuthenticationException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Invalid("令牌载荷解析失败。");
        }

        if (!Guid.TryParse(subject, out var userId) || userId == Guid.Empty)
            throw Invalid("令牌 sub 不是合法用户标识。");
        if (!string.Equals(issuer, _options.Issuer, StringComparison.Ordinal))
            throw Invalid("issuer 不匹配。");
        if (!audiences.Contains(_options.Audience, StringComparer.Ordinal))
            throw Invalid("audience 不匹配。");

        var nowSeconds = now.ToUnixTimeSeconds();
        var skewSeconds = (long)_options.ClockSkew.TotalSeconds;
        if (exp <= nowSeconds - skewSeconds)
            throw Invalid("令牌已过期。");
        if (nbf.HasValue && nbf.Value > nowSeconds + skewSeconds)
            throw Invalid("令牌尚未生效。");
        if (iat.HasValue && iat.Value > nowSeconds + skewSeconds)
            throw Invalid("令牌签发时间晚于当前时间。");

        return new OidcTokenClaims(
            userId,
            subject,
            issuer,
            _options.Audience,
            string.IsNullOrWhiteSpace(jwtId) ? null : jwtId,
            iat.HasValue ? DateTimeOffset.FromUnixTimeSeconds(iat.Value) : DateTimeOffset.UnixEpoch,
            nbf.HasValue ? DateTimeOffset.FromUnixTimeSeconds(nbf.Value) : DateTimeOffset.UnixEpoch,
            DateTimeOffset.FromUnixTimeSeconds(exp),
            algorithm,
            keyId);
    }

    private static bool VerifySignature(OidcSigningKey key, byte[] data, byte[] signature)
    {
        try
        {
            if (key.Algorithm == "RS256")
            {
                using var rsa = RSA.Create();
                rsa.ImportParameters(key.RsaPublicParameters!.Value);
                return rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }

            using var ecdsa = ECDsa.Create();
            ecdsa.ImportParameters(key.EcPublicParameters!.Value);
            return ecdsa.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    private static string ReadRequiredString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw Invalid($"缺少字符串声明：{name}");
        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? throw Invalid($"声明为空：{name}") : text;
    }

    private static IReadOnlyList<string> ReadAudience(JsonElement element)
    {
        if (!element.TryGetProperty("aud", out var value))
            throw Invalid("缺少 aud 声明。");
        if (value.ValueKind == JsonValueKind.String)
        {
            var single = value.GetString();
            return string.IsNullOrWhiteSpace(single)
                ? throw Invalid("aud 声明为空。")
                : [single];
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            var values = value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()).Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item!).ToList();
            return values.Count == 0 ? throw Invalid("aud 声明为空。") : values;
        }

        throw Invalid("aud 声明类型非法。");
    }

    private static long ReadRequiredUnixTime(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number)
            throw Invalid($"缺少数字时间声明：{name}");
        if (!value.TryGetInt64(out var seconds))
            throw Invalid($"时间声明非法：{name}");
        return seconds;
    }

    private static byte[] Base64UrlDecode(string input)
    {
        var normalized = input.Replace('-', '+').Replace('_', '/');
        switch (normalized.Length % 4)
        {
            case 2: normalized += "=="; break;
            case 3: normalized += "="; break;
            case 1: throw Invalid("Base64Url 长度非法。");
        }

        return Convert.FromBase64String(normalized);
    }

    private static IdentityAuthenticationException Invalid(string message) =>
        new("INVALID_TOKEN", message);
}
