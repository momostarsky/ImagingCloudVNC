using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace CloudVNA.Spike.Sp0B;

internal sealed class DigestValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

internal static partial class DigestHeader
{
    [GeneratedRegex("^[A-Za-z0-9+/]{43}=$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Base64Pattern();

    public static byte[] ParseSha256(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            throw new DigestValidationException("ING_DIGEST_INVALID", "Digest header missing");
        }

        foreach (var rawItem in header.Split(','))
        {
            var item = rawItem.Trim();
            var equalsIndex = item.IndexOf('=');
            if (equalsIndex <= 0)
            {
                continue;
            }

            var name = item[..equalsIndex].Trim();
            if (!name.Equals("sha-256", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = item[(equalsIndex + 1)..].Trim();
            if (value.Length < 3 || value[0] != ':' || value[^1] != ':')
            {
                throw new DigestValidationException("ING_DIGEST_INVALID", "sha-256 must use RFC 9530 byte sequence syntax");
            }

            var base64 = value[1..^1];
            if (!Sha256Base64Pattern().IsMatch(base64))
            {
                throw new DigestValidationException("ING_DIGEST_INVALID", "sha-256 Base64 must be canonical 32-byte digest");
            }

            byte[] decoded;
            try
            {
                decoded = Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                throw new DigestValidationException("ING_DIGEST_INVALID", "sha-256 Base64 decode failed");
            }

            if (decoded.Length != 32)
            {
                throw new DigestValidationException("ING_DIGEST_INVALID", "sha-256 digest must be exactly 32 bytes");
            }

            return decoded;
        }

        throw new DigestValidationException("ING_DIGEST_INVALID", "sha-256 algorithm missing from Digest header");
    }

    public static string FormatSha256(byte[] digest)
    {
        if (digest.Length != 32)
        {
            throw new ArgumentException("SHA-256 digest must be 32 bytes", nameof(digest));
        }

        return $"sha-256=:{Convert.ToBase64String(digest)}:";
    }

    public static int RunSelfTest()
    {
        var abcDigest = SHA256.HashData("abc"u8);
        var abcHeader = "sha-256=:ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=:";
        var validCases = new[]
        {
            (Header: abcHeader, Expected: abcDigest),
            (Header: $"sha-512=:AAAA:, {abcHeader}, foo=:YmFy:", Expected: abcDigest),
        };

        var passed = 0;
        foreach (var testCase in validCases)
        {
            var parsed = ParseSha256(testCase.Header);
            if (!CryptographicOperations.FixedTimeEquals(parsed, testCase.Expected))
            {
                Console.Error.WriteLine("SP0B_DIGEST_SELFTEST=FAIL reason=valid_vector_mismatch");
                return 1;
            }

            if (FormatSha256(parsed) != abcHeader)
            {
                Console.Error.WriteLine("SP0B_DIGEST_SELFTEST=FAIL reason=format_roundtrip_mismatch");
                return 1;
            }

            passed++;
        }

        var invalidCases = new[]
        {
            "sha-256=ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=",
            "sha-256=:ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad:",
            "sha-512=:ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=:",
            "sha-256=:YWJj:",
            "sha-256=:ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAF!0=:",
            "sha-256=:ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=:extra",
        };
        foreach (var header in invalidCases)
        {
            try
            {
                _ = ParseSha256(header);
                Console.Error.WriteLine($"SP0B_DIGEST_SELFTEST=FAIL reason=invalid_accepted header={header}");
                return 1;
            }
            catch (DigestValidationException ex) when (ex.Code == "ING_DIGEST_INVALID")
            {
                passed++;
            }
        }

        Console.WriteLine($"SP0B_DIGEST_SELFTEST=PASS valid_cases={validCases.Length} invalid_cases={invalidCases.Length} total={passed}");
        return 0;
    }
}
