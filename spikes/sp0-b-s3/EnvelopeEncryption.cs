using System.Security.Cryptography;
using System.Text;

namespace CloudVNA.Spike.Sp0B;

internal sealed record EnvelopeContext(string TenantId, string StorageProfileId, string ObjectId);

internal sealed class EnvelopeValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

internal interface IKmsKeyProvider
{
    string KeyId { get; }

    byte[] WrapDataKey(byte[] dataKey, byte[] associatedData);

    byte[] UnwrapDataKey(byte[] wrappedKey, byte[] associatedData);
}

internal sealed class LocalKmsKeyProvider : IKmsKeyProvider
{
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private readonly byte[] _kek = new byte[KeyBytes];

    public LocalKmsKeyProvider()
    {
        RandomNumberGenerator.Fill(_kek);
    }

    public string KeyId => "sp0b-local-kek-v1";

    public byte[] WrapDataKey(byte[] dataKey, byte[] associatedData)
    {
        if (dataKey.Length != KeyBytes)
        {
            throw new ArgumentException("data key must be 32 bytes", nameof(dataKey));
        }

        var nonce = new byte[NonceBytes];
        var tag = new byte[TagBytes];
        RandomNumberGenerator.Fill(nonce);
        var wrapped = new byte[NonceBytes + TagBytes + KeyBytes];
        using var aes = new AesGcm(_kek, TagBytes);
        aes.Encrypt(
            nonce,
            dataKey,
            wrapped.AsSpan(NonceBytes + TagBytes, KeyBytes),
            tag,
            associatedData);
        nonce.CopyTo(wrapped, 0);
        tag.CopyTo(wrapped, NonceBytes);
        return wrapped;
    }

    public byte[] UnwrapDataKey(byte[] wrappedKey, byte[] associatedData)
    {
        if (wrappedKey.Length != NonceBytes + TagBytes + KeyBytes)
        {
            throw new CryptographicException("wrapped data key length is invalid");
        }

        var dataKey = new byte[KeyBytes];
        using var aes = new AesGcm(_kek, TagBytes);
        aes.Decrypt(
            wrappedKey.AsSpan(0, NonceBytes),
            wrappedKey.AsSpan(NonceBytes + TagBytes, KeyBytes),
            wrappedKey.AsSpan(NonceBytes, TagBytes),
            dataKey,
            associatedData);
        return dataKey;
    }
}

internal static class EnvelopeAesGcm
{
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int MaxFieldBytes = 1024 * 1024;
    private static readonly byte[] Magic = "CVNAENV1"u8.ToArray();

    public static byte[] Seal(byte[] plaintext, EnvelopeContext context, IKmsKeyProvider kms)
    {
        var dataKey = new byte[KeyBytes];
        var nonce = new byte[NonceBytes];
        var tag = new byte[TagBytes];
        RandomNumberGenerator.Fill(dataKey);
        RandomNumberGenerator.Fill(nonce);
        try
        {
            var dataAad = BuildAad(context);
            var wrapAad = BuildWrapAad(context, kms.KeyId);
            var ciphertext = new byte[plaintext.Length];
            using (var aes = new AesGcm(dataKey, TagBytes))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag, dataAad);
            }

            var wrappedKey = kms.WrapDataKey(dataKey, wrapAad);
            return Serialize(kms.KeyId, wrappedKey, nonce, tag, ciphertext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    public static byte[] Open(byte[] envelope, EnvelopeContext context, IKmsKeyProvider kms)
    {
        var parsed = Parse(envelope);
        if (!string.Equals(parsed.KeyId, kms.KeyId, StringComparison.Ordinal))
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", "envelope key id mismatch");
        }

        var dataAad = BuildAad(context);
        var wrapAad = BuildWrapAad(context, parsed.KeyId);
        byte[] dataKey;
        try
        {
            dataKey = kms.UnwrapDataKey(parsed.WrappedKey, wrapAad);
        }
        catch (CryptographicException)
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_AUTH_FAILED", "wrapped data key authentication failed");
        }

        try
        {
            var plaintext = new byte[parsed.Ciphertext.Length];
            using var aes = new AesGcm(dataKey, TagBytes);
            aes.Decrypt(parsed.Nonce, parsed.Ciphertext, parsed.Tag, plaintext, dataAad);
            return plaintext;
        }
        catch (CryptographicException)
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_AUTH_FAILED", "payload authentication failed");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dataKey);
        }
    }

    public static byte[] BuildAad(EnvelopeContext context)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        WriteField(writer, "cvna-envelope-v1");
        WriteField(writer, context.TenantId);
        WriteField(writer, context.StorageProfileId);
        WriteField(writer, context.ObjectId);
        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] BuildWrapAad(EnvelopeContext context, string keyId)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        WriteField(writer, "cvna-envelope-wrap-v1");
        WriteField(writer, keyId);
        var contextAad = BuildAad(context);
        writer.Write(contextAad.Length);
        writer.Write(contextAad);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteField(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private static byte[] Serialize(
        string keyId,
        byte[] wrappedKey,
        byte[] nonce,
        byte[] tag,
        byte[] ciphertext)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(keyId);
        writer.Write(wrappedKey.Length);
        writer.Write(wrappedKey);
        writer.Write(nonce.Length);
        writer.Write(nonce);
        writer.Write(tag.Length);
        writer.Write(tag);
        writer.Write(ciphertext.Length);
        writer.Write(ciphertext);
        writer.Flush();
        return stream.ToArray();
    }

    private static ParsedEnvelope Parse(byte[] envelope)
    {
        if (envelope.Length < Magic.Length + sizeof(int))
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", "envelope is truncated");
        }

        if (!envelope.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", "envelope magic mismatch");
        }

        try
        {
            using var stream = new MemoryStream(envelope, Magic.Length, envelope.Length - Magic.Length, writable: false);
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false);
            var keyId = reader.ReadString();
            if (string.IsNullOrWhiteSpace(keyId) || keyId.Length > 128)
            {
                throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", "envelope key id is invalid");
            }

            var wrappedKey = ReadField(reader, "wrapped key", NonceBytes + TagBytes + KeyBytes);
            var nonce = ReadField(reader, "nonce", NonceBytes);
            var tag = ReadField(reader, "tag", TagBytes);
            var ciphertext = ReadVariableField(reader, "ciphertext", MaxFieldBytes);
            if (stream.Position != stream.Length)
            {
                throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", "envelope has trailing bytes");
            }

            return new ParsedEnvelope(keyId, wrappedKey, nonce, tag, ciphertext);
        }
        catch (EndOfStreamException)
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", "envelope is truncated");
        }
    }

    private static byte[] ReadField(BinaryReader reader, string name, int expectedLength)
    {
        var length = reader.ReadInt32();
        if (length != expectedLength)
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", $"envelope {name} length is invalid");
        }

        var bytes = reader.ReadBytes(length);
        if (bytes.Length != length)
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", $"envelope {name} is truncated");
        }

        return bytes;
    }

    private static byte[] ReadVariableField(BinaryReader reader, string name, int maxLength)
    {
        var length = reader.ReadInt32();
        if (length < 0 || length > maxLength)
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", $"envelope {name} length is invalid");
        }

        var bytes = reader.ReadBytes(length);
        if (bytes.Length != length)
        {
            throw new EnvelopeValidationException("ING_ENVELOPE_INVALID", $"envelope {name} is truncated");
        }

        return bytes;
    }

    private sealed record ParsedEnvelope(
        string KeyId,
        byte[] WrappedKey,
        byte[] Nonce,
        byte[] Tag,
        byte[] Ciphertext);
}
