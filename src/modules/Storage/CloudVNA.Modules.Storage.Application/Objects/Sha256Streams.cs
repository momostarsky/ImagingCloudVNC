using System.Security.Cryptography;

namespace CloudVNA.Modules.Storage.Application.Objects;

/// <summary>只进流包装：读取上游字节时增量计算 SHA-256，用于替代 Provider ETag 作为内容摘要来源。</summary>
internal sealed class Sha256ReadStream : Stream
{
    private readonly Stream _inner;
    private readonly bool _leaveOpen;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long _bytesRead;
    private bool _digestTaken;
    private bool _hashDisposed;

    public Sha256ReadStream(Stream inner, bool leaveOpen)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (!inner.CanRead)
        {
            throw new ArgumentException("上游流必须可读。", nameof(inner));
        }

        _inner = inner;
        _leaveOpen = leaveOpen;
    }

    public long BytesRead => _bytesRead;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public string GetDigestHex()
    {
        if (!_digestTaken)
        {
            _digestTaken = true;
            HashHex = Convert.ToHexStringLower(_hash.GetHashAndReset());
        }

        DisposeHash();
        return HashHex;
    }

    /// <summary>无论成功失败都释放增量哈希资源；可由流释放后的调用方安全调用。</summary>
    public void DisposeHash()
    {
        if (_hashDisposed)
        {
            return;
        }

        _hashDisposed = true;
        _hash.Dispose();
    }

    private string HashHex { get; set; } = string.Empty;

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        Append(buffer.AsSpan(offset, read));
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken);
        Append(buffer.Span[..read]);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_leaveOpen)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        if (!_leaveOpen)
        {
            await _inner.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            return;
        }

        _bytesRead += bytes.Length;
        _hash.AppendData(bytes);
    }
}

/// <summary>读取校验流：在到达 EOF 时按已提交元数据校验长度与 SHA-256，不匹配抛出完整性错误。</summary>
public sealed class Sha256VerifyingReadStream : Stream
{
    private readonly Stream _inner;
    private readonly string _expectedSha256;
    private readonly long _expectedLength;
    private readonly bool _leaveOpen;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private long _bytesRead;
    private bool _verified;
    private bool _mismatchDetected;

    internal Sha256VerifyingReadStream(Stream inner, string expectedSha256, long expectedLength, bool leaveOpen)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (!inner.CanRead)
        {
            throw new ArgumentException("上游流必须可读。", nameof(inner));
        }

        _inner = inner;
        _expectedSha256 = expectedSha256;
        _expectedLength = expectedLength;
        _leaveOpen = leaveOpen;
    }

    public bool IsVerified => _verified;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => _expectedLength;

    public override long Position
    {
        get => _bytesRead;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        Process(buffer.AsSpan(offset, read));
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken);
        Process(buffer.Span[..read]);
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hash.Dispose();
            if (!_leaveOpen)
            {
                _inner.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        _hash.Dispose();
        if (!_leaveOpen)
        {
            await _inner.DisposeAsync();
        }

        GC.SuppressFinalize(this);
    }

    private void Process(ReadOnlySpan<byte> bytes)
    {
        if (_mismatchDetected)
        {
            return;
        }

        if (bytes.Length == 0)
        {
            VerifyAtEnd();
            return;
        }

        _bytesRead += bytes.Length;
        if (_bytesRead > _expectedLength)
        {
            Fail("读取字节数超过已提交元数据记录的长度。");
        }

        _hash.AppendData(bytes);
    }

    private void VerifyAtEnd()
    {
        if (_verified)
        {
            return;
        }

        if (_bytesRead != _expectedLength)
        {
            Fail($"对象长度与已提交元数据不一致（元数据 {_expectedLength}，读取 {_bytesRead}）。");
        }

        var actual = Convert.ToHexStringLower(_hash.GetHashAndReset());
        if (!string.Equals(actual, _expectedSha256, StringComparison.Ordinal))
        {
            Fail("对象 SHA-256 与已提交元数据不一致。");
        }

        _verified = true;
    }

    private void Fail(string message)
    {
        _mismatchDetected = true;
        throw new StorageObjectStoreException(StorageObjectStoreErrorCodes.IntegrityMismatch, message);
    }
}
