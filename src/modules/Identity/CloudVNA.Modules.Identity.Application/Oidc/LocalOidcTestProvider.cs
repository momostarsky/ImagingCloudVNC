using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CloudVNA.Modules.Identity.Application.Oidc;

/// <summary>
/// 本地 OIDC 等价测试提供方（不替代外部 Keycloak 容器 IdP）：
/// 运行期生成 RSA 私钥并仅在内存持有，签发标准 RS256 JWT 并提供 JWKS 公钥文档；
/// 私钥不落盘、不写日志，进程结束即销毁。
/// </summary>
public sealed class LocalOidcTestProvider : IDisposable
{
    private readonly RSA _rsa;
    private readonly byte[] _rsaPublicModulus;
    private readonly byte[] _rsaPublicExponent;

    public LocalOidcTestProvider(string issuer, string audience, string? keyId = null)
    {
        if (string.IsNullOrWhiteSpace(issuer)) throw new ArgumentException("Issuer 不能为空。", nameof(issuer));
        if (string.IsNullOrWhiteSpace(audience)) throw new ArgumentException("Audience 不能为空。", nameof(audience));
        Issuer = issuer;
        Audience = audience;
        KeyId = string.IsNullOrWhiteSpace(keyId) ? "local-oidc-" + Guid.NewGuid().ToString("N")[..12] : keyId;
        _rsa = RSA.Create(2048);
        var parameters = _rsa.ExportParameters(includePrivateParameters: false);
        _rsaPublicModulus = parameters.Modulus!;
        _rsaPublicExponent = parameters.Exponent!;
    }

    public string Issuer { get; }

    public string Audience { get; }

    public string KeyId { get; }

    public OidcSigningKey GetPublicSigningKey() =>
        new(KeyId, "RS256", RsaPublicParameters: _rsa.ExportParameters(includePrivateParameters: false));

    public string ExportJwksJson()
    {
        var jwks = new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    alg = "RS256",
                    kid = KeyId,
                    n = Base64UrlEncode(_rsaPublicModulus),
                    e = Base64UrlEncode(_rsaPublicExponent),
                },
            },
        };
        return JsonSerializer.Serialize(jwks);
    }

    public string CreateToken(
        Guid subject,
        DateTimeOffset now,
        TimeSpan lifetime,
        string? jwtId = null,
        string? issuerOverride = null,
        string? audienceOverride = null,
        TimeSpan? notBeforeOffset = null,
        string? algorithmOverride = null)
    {
        if (subject == Guid.Empty) throw new ArgumentException("Subject 不能为空。", nameof(subject));
        var header = new Dictionary<string, object>
        {
            ["alg"] = algorithmOverride ?? "RS256",
            ["typ"] = "JWT",
            ["kid"] = KeyId,
        };
        var payload = new Dictionary<string, object>
        {
            ["sub"] = subject.ToString("D"),
            ["iss"] = issuerOverride ?? Issuer,
            ["aud"] = audienceOverride ?? Audience,
            ["iat"] = now.ToUnixTimeSeconds(),
            ["nbf"] = now.Add(notBeforeOffset ?? TimeSpan.Zero).ToUnixTimeSeconds(),
            ["exp"] = now.Add(lifetime).ToUnixTimeSeconds(),
            ["jti"] = jwtId ?? Guid.NewGuid().ToString("D"),
        };
        var headerPart = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(header));
        var payloadPart = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signingInput = Encoding.ASCII.GetBytes(headerPart + "." + payloadPart);
        if (string.Equals(algorithmOverride, "none", StringComparison.Ordinal))
        {
            return headerPart + "." + payloadPart + ".";
        }

        var signature = _rsa.SignData(signingInput, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return headerPart + "." + payloadPart + "." + Base64UrlEncode(signature);
    }

    public void Dispose() => _rsa.Dispose();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
