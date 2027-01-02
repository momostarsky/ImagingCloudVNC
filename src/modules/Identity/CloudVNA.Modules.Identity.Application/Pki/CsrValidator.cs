using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CloudVNA.Modules.Identity.Application.Pki;

public sealed class CsrValidationException : InvalidOperationException
{
    public CsrValidationException(string code, string message)
        : base($"{code}: {message}")
    {
        Code = code;
    }

    public string Code { get; }
}

public sealed record ValidatedCsr(
    byte[] Der,
    Guid GatewayId,
    string Subject,
    string KeyAlgorithm,
    int KeySizeBits,
    string SignatureAlgorithm,
    IReadOnlyList<string> SanUris,
    string DerSha256);

/// <summary>
/// Gateway 机器 CSR 校验：严格验签、密钥强度（RSA ≥3072 或 ECDSA P-256/P-384/P-521）、
/// 必须含 clientAuth EKU 与唯一 urn:cloudvna:gateway:&lt;gatewayId&gt; SAN URI。
/// </summary>
public sealed class CsrValidator
{
    public const string GatewayUriPrefix = "urn:cloudvna:gateway:";
    private const string ClientAuthOid = "1.3.6.1.5.5.7.3.2";
    private const string RsaOid = "1.2.840.113549.1.1.1";
    private const string EcPublicKeyOid = "1.2.840.10045.2.1";

    public ValidatedCsr Validate(byte[]? csrDer, Guid expectedGatewayId)
    {
        if (expectedGatewayId == Guid.Empty) throw new ArgumentException("expectedGatewayId 不能为空。", nameof(expectedGatewayId));
        if (csrDer is null || csrDer.Length == 0)
            throw Invalid("CSR 为空。");

        CertificateRequest inspection;
        try
        {
            inspection = CertificateRequest.LoadSigningRequest(
                csrDer,
                HashAlgorithmName.SHA256,
                CertificateRequestLoadOptions.SkipSignatureValidation | CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions);
        }
        catch (Exception)
        {
            throw Invalid("CSR 解析失败。");
        }

        var keyOid = inspection.PublicKey.Oid.Value;
        string keyAlgorithm;
        int keySizeBits;
        HashAlgorithmName signatureHash;
        RSASignaturePadding? padding;
        if (string.Equals(keyOid, RsaOid, StringComparison.Ordinal))
        {
            using var rsa = inspection.PublicKey.GetRSAPublicKey();
            if (rsa is null) throw Invalid("RSA 公钥解析失败。");
            keyAlgorithm = "RSA";
            keySizeBits = rsa.KeySize;
            if (keySizeBits < 3072 || keySizeBits > 8192)
                throw Invalid($"RSA 密钥长度 {keySizeBits} 不满足 3072-8192 位要求。");
            signatureHash = HashAlgorithmName.SHA256;
            padding = RSASignaturePadding.Pkcs1;
        }
        else if (string.Equals(keyOid, EcPublicKeyOid, StringComparison.Ordinal))
        {
            using var ecdsa = inspection.PublicKey.GetECDsaPublicKey();
            if (ecdsa is null) throw Invalid("ECDSA 公钥解析失败。");
            keyAlgorithm = "ECDSA";
            keySizeBits = ecdsa.KeySize;
            if (keySizeBits is not (256 or 384 or 521))
                throw Invalid($"ECDSA 曲线位数 {keySizeBits} 不受支持（仅允许 P-256/P-384/P-521）。");
            signatureHash = HashAlgorithmName.SHA256;
            padding = null;
        }
        else
        {
            throw Invalid($"不支持的密钥算法 OID：{keyOid}");
        }

        // 严格验签（不使用 SkipSignatureValidation）。
        try
        {
            var verified = CertificateRequest.LoadSigningRequest(
                csrDer,
                signatureHash,
                CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions,
                padding);
            if (!string.Equals(verified.PublicKey.Oid.Value, keyOid, StringComparison.Ordinal))
                throw Invalid("CSR 公钥与验签结果不一致。");
        }
        catch (CsrValidationException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Invalid("CSR 签名校验失败。");
        }

        var subjectName = ReadSubject(csrDer);
        if (string.IsNullOrWhiteSpace(subjectName))
            throw Invalid("CSR Subject 不能为空。");

        var extensions = inspection.CertificateExtensions;
        var eku = extensions.FirstOrDefault(ext => ext.Oid?.Value == "2.5.29.37");
        if (eku is null)
            throw Invalid("CSR 缺少 ExtendedKeyUsage 扩展。");
        bool hasClientAuth;
        try
        {
            var ekuReader = new AsnReader(eku.RawData, AsnEncodingRules.DER);
            var ekuSequence = ekuReader.ReadSequence();
            hasClientAuth = false;
            while (ekuSequence.HasData)
            {
                if (string.Equals(ekuSequence.ReadObjectIdentifier(), ClientAuthOid, StringComparison.Ordinal))
                {
                    hasClientAuth = true;
                }
            }
        }
        catch (Exception)
        {
            throw Invalid("CSR ExtendedKeyUsage 解析失败。");
        }

        if (!hasClientAuth)
            throw Invalid("CSR 缺少 clientAuth EKU。");

        var san = extensions.FirstOrDefault(ext => ext.Oid?.Value == "2.5.29.17");
        if (san is null)
            throw Invalid("CSR 缺少 SubjectAlternativeName 扩展。");
        var uris = ReadUriNames(san.RawData);
        if (uris.Count == 0)
            throw Invalid("CSR SAN 缺少 URI 标识。");
        var matching = uris.Where(uri => uri.StartsWith(GatewayUriPrefix, StringComparison.Ordinal)).ToList();
        if (matching.Count != 1)
            throw Invalid("CSR SAN 必须包含且仅包含一个 Gateway URI 标识。");
        if (uris.Count != 1)
            throw Invalid("CSR SAN 不允许包含额外 URI。");
        var rawGateway = matching[0][GatewayUriPrefix.Length..];
        if (!Guid.TryParse(rawGateway, out var gatewayId) || gatewayId == Guid.Empty)
            throw Invalid("CSR Gateway URI 中的 gatewayId 非法。");
        if (gatewayId != expectedGatewayId)
            throw Invalid("CSR Gateway 标识与待绑定 Gateway 不一致。");

        var derHash = Convert.ToHexString(SHA256.HashData(csrDer)).ToLowerInvariant();
        return new ValidatedCsr(
            csrDer.ToArray(),
            gatewayId,
            subjectName,
            keyAlgorithm,
            keySizeBits,
            "SHA256",
            uris,
            derHash);
    }

    private static string ReadSubject(byte[] csrDer)
    {
        try
        {
            var reader = new AsnReader(csrDer, AsnEncodingRules.DER);
            var request = reader.ReadSequence();
            var info = request.ReadSequence();
            info.ReadInteger(); // version
            var subjectEncoded = info.ReadEncodedValue().ToArray();
            return new X500DistinguishedName(subjectEncoded).Name;
        }
        catch (Exception)
        {
            throw Invalid("CSR Subject 解析失败。");
        }
    }

    private static IReadOnlyList<string> ReadUriNames(byte[] sanRawData)
    {
        var result = new List<string>();
        try
        {
            var reader = new AsnReader(sanRawData, AsnEncodingRules.DER);
            var sequence = reader.ReadSequence();
            while (sequence.HasData)
            {
                var tag = sequence.PeekTag();
                if (tag.TagClass == TagClass.ContextSpecific && tag.TagValue == 6)
                {
                    var uri = sequence.ReadCharacterString(UniversalTagNumber.IA5String, new Asn1Tag(TagClass.ContextSpecific, 6));
                    result.Add(uri);
                }
                else
                {
                    sequence.ReadEncodedValue();
                }
            }

            if (reader.HasData) throw Invalid("SAN 扩展包含多余数据。");
        }
        catch (CsrValidationException)
        {
            throw;
        }
        catch (Exception)
        {
            throw Invalid("CSR SAN 扩展解析失败。");
        }

        return result;
    }

    private static CsrValidationException Invalid(string message) => new("INVALID_CSR", message);
}
