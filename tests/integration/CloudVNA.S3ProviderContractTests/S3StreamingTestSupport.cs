using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;

namespace CloudVNA.S3ProviderContractTests;

internal readonly record struct RssSampleRow(string Phase, long ElapsedMs, long RssBytes, long CgroupBytes, long ManagedHeapBytes);

/// <summary>确定性高熵不可压缩流，用于 TC-STO-007/017 的流式上传与校验，禁止 Seek/Length 读取。</summary>
internal sealed class DeterministicContentStream : Stream
{
    private readonly long _length;
    private ulong _state;
    private long _remaining;
    private long _position;
    private ulong _block;
    private int _blockIndex = sizeof(ulong);

    public DeterministicContentStream(long length, ulong seed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _length = length;
        _remaining = length;
        _state = seed == 0 ? 0x9E3779B97F4A7C15ul : seed;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException("确定性流禁止访问 Length。");

    public override long Position
    {
        get => throw new NotSupportedException("确定性流禁止访问 Position。");
        set => throw new NotSupportedException("确定性流禁止访问 Position。");
    }

    public override int Read(byte[] buffer, int offset, int count) => Fill(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer) => Fill(buffer);

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Fill(buffer.Span));
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Fill(buffer.AsSpan(offset, count)));
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("确定性流禁止 Seek。");

    public override void SetLength(long value) => throw new NotSupportedException("确定性流禁止 SetLength。");

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("确定性流禁止 Write。");

    private int Fill(Span<byte> destination)
    {
        var count = (int)Math.Min(destination.Length, _remaining);
        for (var i = 0; i < count; i++)
        {
            if (_blockIndex == sizeof(ulong))
            {
                _state += 0x9E3779B97F4A7C15ul;
                var value = _state;
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9ul;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBul;
                _block = value ^ (value >> 31);
                _blockIndex = 0;
            }

            destination[i] = (byte)(_block >> (_blockIndex * 8));
            _blockIndex++;
        }

        _position += count;
        _remaining -= count;
        return count;
    }
}

/// <summary>在 Provider 读取源流的同时增量计算 SHA-256，不额外缓冲整对象。</summary>
internal sealed class HashingReadStream : Stream
{
    private readonly Stream _inner;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private bool _completed;
    private string? _digest;

    public HashingReadStream(Stream inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (!inner.CanRead)
        {
            throw new ArgumentException("待包装流必须可读。", nameof(inner));
        }

        _inner = inner;
    }

    public long BytesRead { get; private set; }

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
        if (_digest is null)
        {
            _completed = true;
            _digest = Convert.ToHexString(_hash.GetHashAndReset());
        }

        return _digest;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        Track(buffer.AsSpan(offset, read));
        return read;
    }

    public override int Read(Span<byte> buffer)
    {
        var read = _inner.Read(buffer);
        Track(buffer[..read]);
        return read;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await _inner.ReadAsync(buffer, cancellationToken);
        Track(buffer.Span[..read]);
        return read;
    }

    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        var read = await _inner.ReadAsync(buffer, offset, count, cancellationToken);
        Track(buffer.AsSpan(offset, read));
        return read;
    }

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
            if (!_completed)
            {
                _completed = true;
                _digest = Convert.ToHexString(_hash.GetHashAndReset());
            }

            _hash.Dispose();
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Track(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            return;
        }

        _hash.AppendData(bytes);
        BytesRead += bytes.Length;
    }
}

internal readonly record struct RssSummary(
    long BaselineRssBytes,
    long PeakRssBytes,
    long DeltaRssBytes,
    long PeakCgroupBytes,
    long BaselineCgroupBytes,
    long PeakHeapBytes,
    long MemoryLimitBytes);

/// <summary>进程 RSS/cgroup memory.current 采样器；输出 TC-STO-017 原始采样 CSV 与峰值增量。</summary>
internal sealed class RssSampler : IAsyncDisposable
{
    private const int SampleIntervalMs = 50;
    private static readonly object CsvWriteLock = new();
    private readonly string _scenario;
    private readonly string? _csvPath;
    private readonly long _startTimestamp = Stopwatch.GetTimestamp();
    private readonly long _baselineRss;
    private readonly long _baselineCgroup;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<RssSampleRow> _rows = [];
    private readonly Task _loop;
    private volatile string _phase = "baseline";
    private long _peakRss;
    private long _peakCgroup;
    private long _peakHeap;
    private long _memoryLimitBytes;

    public RssSampler(string scenario)
    {
        _scenario = scenario;
        _csvPath = Environment.GetEnvironmentVariable("CLOUDVNA_S3_RSS_CSV_PATH");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        _memoryLimitBytes = RssProbe.ReadCgroupMemoryLimitBytes();
        var baseline = RssProbe.ReadSnapshot(0, "baseline");
        _baselineRss = baseline.RssBytes;
        _baselineCgroup = baseline.CgroupBytes;
        _peakRss = baseline.RssBytes;
        _peakCgroup = baseline.CgroupBytes;
        _peakHeap = baseline.ManagedHeapBytes;
        _rows.Add(baseline);
        _loop = Task.Run(SampleLoopAsync);
    }

    public string Scenario => _scenario;

    public void SetPhase(string phase) => _phase = phase;

    public RssSummary StopAndFlush()
    {
        _cts.Cancel();
        try
        {
            _loop.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // 采样循环正常取消。
        }

        Capture("final");
        WriteCsv();
        return new RssSummary(
            _baselineRss,
            Interlocked.Read(ref _peakRss),
            Math.Max(0, Interlocked.Read(ref _peakRss) - _baselineRss),
            Interlocked.Read(ref _peakCgroup),
            _baselineCgroup,
            Interlocked.Read(ref _peakHeap),
            _memoryLimitBytes);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_cts.IsCancellationRequested)
        {
            await Task.Run(StopAndFlush);
        }

        _cts.Dispose();
    }

    private async Task SampleLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            Capture(_phase);
            try
            {
                await Task.Delay(SampleIntervalMs, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private void Capture(string phase)
    {
        var elapsedMs = (long)((Stopwatch.GetTimestamp() - _startTimestamp) * 1000.0 / Stopwatch.Frequency);
        var snapshot = RssProbe.ReadSnapshot(elapsedMs, phase);
        lock (_rows)
        {
            _rows.Add(snapshot);
        }

        UpdatePeak(ref _peakRss, snapshot.RssBytes);
        if (snapshot.CgroupBytes > 0)
        {
            UpdatePeak(ref _peakCgroup, snapshot.CgroupBytes);
        }

        UpdatePeak(ref _peakHeap, snapshot.ManagedHeapBytes);
    }

    private static void UpdatePeak(ref long target, long candidate)
    {
        var current = Interlocked.Read(ref target);
        while (candidate > current)
        {
            var observed = Interlocked.CompareExchange(ref target, candidate, current);
            if (observed == current)
            {
                return;
            }

            current = observed;
        }
    }

    private void WriteCsv()
    {
        if (string.IsNullOrWhiteSpace(_csvPath))
        {
            return;
        }

        var directory = Path.GetDirectoryName(_csvPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        lock (CsvWriteLock)
        {
            var exists = File.Exists(_csvPath) && new FileInfo(_csvPath).Length > 0;
            using var writer = new StreamWriter(_csvPath, append: true, new System.Text.UTF8Encoding(false));
            if (!exists)
            {
                writer.WriteLine(
                    "scenario,phase,elapsed_ms,rss_mib,cgroup_memory_current_mib,cgroup_memory_limit_mib,managed_heap_mib");
            }

            lock (_rows)
            {
                foreach (var row in _rows)
                {
                    writer.WriteLine(string.Join(
                        ',',
                        _scenario,
                        row.Phase,
                        row.ElapsedMs.ToString(CultureInfo.InvariantCulture),
                        Mib(row.RssBytes),
                        row.CgroupBytes > 0 ? Mib(row.CgroupBytes) : "-",
                        _memoryLimitBytes > 0 ? Mib(_memoryLimitBytes) : "-",
                        Mib(row.ManagedHeapBytes)));
                }
            }
        }
    }

    private static string Mib(long bytes) => (bytes / 1024.0 / 1024.0).ToString("F3", CultureInfo.InvariantCulture);
}

internal static class RssProbe
{
    public static RssSampleRow ReadSnapshot(long elapsedMs, string phase)
    {
        return new RssSampleRow(
            phase,
            elapsedMs,
            ReadRssBytes(),
            ReadCgroupCurrentBytes(),
            GC.GetTotalMemory(forceFullCollection: false));
    }

    public static long ReadRssBytes()
    {
        try
        {
            foreach (var line in File.ReadLines("/proc/self/status"))
            {
                if (!line.StartsWith("VmRSS:", StringComparison.Ordinal))
                {
                    continue;
                }

                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var kib))
                {
                    return kib * 1024;
                }
            }
        }
        catch (IOException)
        {
            // 非 Linux 回退到进程 WorkingSet。
        }

        return Process.GetCurrentProcess().WorkingSet64;
    }

    public static long ReadCgroupCurrentBytes()
    {
        var path = ResolveMemoryCgroupPath("memory.current");
        if (path is null)
        {
            return 0;
        }

        return ParseBytes(File.ReadAllText(path).Trim());
    }

    public static long ReadCgroupMemoryLimitBytes()
    {
        var path = ResolveMemoryCgroupPath("memory.max");
        if (path is null)
        {
            return 0;
        }

        var raw = File.ReadAllText(path).Trim();
        return raw == "max" ? 0 : ParseBytes(raw);
    }

    private static string? ResolveMemoryCgroupPath(string file)
    {
        try
        {
            var cgroupLine = File.ReadLines("/proc/self/cgroup")
                .FirstOrDefault(line => line.StartsWith("0::", StringComparison.Ordinal));
            if (cgroupLine is null)
            {
                return null;
            }

            var path = "/sys/fs/cgroup" + cgroupLine[3..] + "/" + file;
            return File.Exists(path) ? path : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static long ParseBytes(string raw) =>
        long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes) ? bytes : 0;
}

internal static class StreamingEvidence
{
    public const long OneGiB = 1024L * 1024 * 1024;

    public const long RssThresholdBytes = 256L * 1024 * 1024;

    public static async Task<(string Sha256Hex, long Length)> HashAndCountAsync(
        Stream stream,
        CancellationToken cancellationToken = default)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
        long total = 0;
        try
        {
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                total += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return (Convert.ToHexString(hash.GetHashAndReset()), total);
    }

    public static string Mib(long bytes) => (bytes / 1024.0 / 1024.0).ToString("F2", CultureInfo.InvariantCulture);
}
