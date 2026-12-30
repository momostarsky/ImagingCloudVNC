using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;
using Amazon.S3;
using Amazon.S3.Model;
using System.Net;

namespace CloudVNA.Spike.Sp0B;

internal sealed record MultipartOutcome(
    bool Completed,
    bool DigestMatched,
    byte[] ActualDigest,
    string? ETag,
    int Parts);

internal static class StreamingMultipartPoc
{
    private const long RssThresholdBytes = 256L * 1024 * 1024;

    public static async Task<int> RunAsync(
        IAmazonS3 client,
        string backend,
        string bucket,
        int objectSizeMiB,
        int partSizeMiB,
        bool createBucket,
        CancellationToken cancellationToken)
    {
        if (objectSizeMiB < 100 || partSizeMiB < 5 || partSizeMiB > objectSizeMiB)
        {
            Console.Error.WriteLine("SP0B_S02=FAIL reason=invalid_size_arguments");
            return 1;
        }

        var totalBytes = (long)objectSizeMiB * 1024 * 1024;
        var partBytes = partSizeMiB * 1024 * 1024;
        var token = Guid.NewGuid().ToString("N");
        var successKey = $"sp0b-s02/{token}/success.bin";
        var abortedKey = $"sp0b-s02/{token}/aborted-partial.bin";
        var mismatchKey = $"sp0b-s02/{token}/digest-mismatch.bin";
        var seed = 0x5A17_2026u;

        Console.WriteLine($"SP0B_S02_ENV backend={backend} bucket={bucket} object_size_mib={objectSizeMiB} part_size_mib={partSizeMiB}");
        await EnsureBucketAsync(client, backend, bucket, createBucket, cancellationToken);

        var expectedDigest = await ComputeDigestAsync(totalBytes, seed, cancellationToken);
        var header = DigestHeader.FormatSha256(expectedDigest);
        var parsedHeaderDigest = DigestHeader.ParseSha256(header);
        Console.WriteLine($"SP0B_DIGEST_PARSE=PASS algorithm=sha-256 bytes=32 header_roundtrip=true header={header}");

        GC.Collect();
        GC.WaitForPendingFinalizers();
        var baselineRss = ReadCurrentRssBytes();
        using var rssCts = new CancellationTokenSource();
        var peakRss = baselineRss;
        var sampler = Task.Run(async () =>
        {
            while (!rssCts.IsCancellationRequested)
            {
                var current = ReadCurrentRssBytes();
                if (current > Interlocked.Read(ref peakRss))
                {
                    Interlocked.Exchange(ref peakRss, current);
                }

                try
                {
                    await Task.Delay(20, rssCts.Token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        });

        try
        {
            var success = await UploadMultipartAsync(
                client, bucket, successKey, totalBytes, partBytes, seed, parsedHeaderDigest, cancellationToken);
            if (!success.Completed || !success.DigestMatched)
            {
                Console.Error.WriteLine($"SP0B_MULTIPART_UPLOAD=FAIL reason=digest_or_complete_failed matched={success.DigestMatched}");
                return 1;
            }

            var partsExpected = (int)((totalBytes + partBytes - 1) / partBytes);
            Console.WriteLine(
                $"SP0B_MULTIPART_UPLOAD=PASS object_key={successKey} object_size_bytes={totalBytes} " +
                $"part_size_bytes={partBytes} parts={success.Parts} expected_parts={partsExpected} etag={success.ETag}");

            var stored = await DownloadDigestAsync(client, bucket, successKey, cancellationToken);
            var headerEqualsStream = CryptographicOperations.FixedTimeEquals(parsedHeaderDigest, success.ActualDigest);
            var streamEqualsStored = CryptographicOperations.FixedTimeEquals(success.ActualDigest, stored.Digest);
            var sizeMatches = stored.Length == totalBytes;
            var uploadsRemaining = await CountMultipartUploadsAsync(client, bucket, successKey, cancellationToken);
            if (!headerEqualsStream || !streamEqualsStored || !sizeMatches || uploadsRemaining != 0)
            {
                Console.Error.WriteLine(
                    $"SP0B_SHA256_MATCH=FAIL header_vs_stream={headerEqualsStream} stream_vs_stored={streamEqualsStored} " +
                    $"size_match={sizeMatches} uploads_remaining={uploadsRemaining}");
                return 1;
            }

            Console.WriteLine(
                "SP0B_SHA256_MATCH=PASS header_vs_stream=equal stream_vs_stored=equal " +
                $"stored_size_bytes={stored.Length} consistency=1/1 uploads_remaining=0");
            Console.WriteLine(
                $"SP0B_ETAG_NOTE multipart_etag_is_content_sha256=false etag={success.ETag} " +
                $"sha256_base64={Convert.ToBase64String(success.ActualDigest)}");

            var partial = await AbortPartialAsync(client, bucket, abortedKey, partBytes, seed, cancellationToken);
            var partialUploads = await CountMultipartUploadsAsync(client, bucket, abortedKey, cancellationToken);
            var partialExists = await ObjectExistsAsync(client, bucket, abortedKey, cancellationToken);
            if (partial != 2 || partialUploads != 0 || partialExists)
            {
                Console.Error.WriteLine(
                    $"SP0B_ABORT_PARTIAL=FAIL parts_uploaded={partial} uploads_remaining={partialUploads} object_present={partialExists}");
                return 1;
            }

            Console.WriteLine(
                $"SP0B_ABORT_PARTIAL=PASS parts_uploaded={partial} uploads_remaining=0 object_present=false");

            var mismatchSeed = seed ^ 0xA5A5_5A5Au;
            var mismatch = await UploadMultipartAsync(
                client, bucket, mismatchKey, partBytes * 2, partBytes, mismatchSeed, parsedHeaderDigest, cancellationToken);
            var mismatchUploads = await CountMultipartUploadsAsync(client, bucket, mismatchKey, cancellationToken);
            var mismatchExists = await ObjectExistsAsync(client, bucket, mismatchKey, cancellationToken);
            if (mismatch.Completed || mismatch.DigestMatched || mismatchUploads != 0 || mismatchExists)
            {
                Console.Error.WriteLine(
                    "SP0B_DIGEST_MISMATCH_ABORT=FAIL completed=" + mismatch.Completed +
                    $" matched={mismatch.DigestMatched} uploads_remaining={mismatchUploads} object_present={mismatchExists}");
                return 1;
            }

            Console.WriteLine(
                "SP0B_DIGEST_MISMATCH_ABORT=PASS error=ING_DIGEST_MISMATCH " +
                $"uploads_remaining=0 object_present=false parts_uploaded={mismatch.Parts}");
        }
        finally
        {
            rssCts.Cancel();
            try
            {
                await sampler;
            }
            catch (OperationCanceledException)
            {
                // 采样任务正常取消
            }
        }

        var finalRss = ReadCurrentRssBytes();
        var observedPeak = Math.Max(Interlocked.Read(ref peakRss), finalRss);
        var deltaBytes = Math.Max(0, observedPeak - baselineRss);
        var baselineMiB = baselineRss / 1024.0 / 1024.0;
        var peakMiB = observedPeak / 1024.0 / 1024.0;
        var deltaMiB = deltaBytes / 1024.0 / 1024.0;
        Console.WriteLine($"SP0B_RSS_BASELINE_MIB={baselineMiB:F2}");
        Console.WriteLine($"SP0B_RSS_PEAK_MIB={peakMiB:F2}");
        Console.WriteLine($"SP0B_RSS_DELTA_MIB={deltaMiB:F2} threshold_mib=256");
        if (deltaBytes >= RssThresholdBytes)
        {
            Console.Error.WriteLine($"SP0B_RSS_CHECK=FAIL delta_mib={deltaMiB:F2} threshold_mib=256");
            return 1;
        }

        Console.WriteLine($"SP0B_RSS_CHECK=PASS delta_mib={deltaMiB:F2} threshold_mib=256");
        Console.WriteLine("SP0B_S02_STREAMING=PASS");
        return 0;
    }

    private static async Task EnsureBucketAsync(
        IAmazonS3 client,
        string backend,
        string bucket,
        bool createBucket,
        CancellationToken cancellationToken)
    {
        try
        {
            var head = await client.HeadBucketAsync(new HeadBucketRequest { BucketName = bucket }, cancellationToken);
            if (head.HttpStatusCode == HttpStatusCode.OK)
            {
                return;
            }
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            if (!createBucket || backend != "minio")
            {
                throw;
            }

            await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket }, cancellationToken);
            return;
        }
    }

    private static async Task<byte[]> ComputeDigestAsync(long totalBytes, uint seed, CancellationToken cancellationToken)
    {
        using var stream = new PatternStream(totalBytes, seed);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
        try
        {
            var total = 0;
            while (total < totalBytes)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                hash.AppendData(buffer, 0, read);
                total += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return hash.GetHashAndReset();
    }

    private static async Task<MultipartOutcome> UploadMultipartAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        long totalBytes,
        long partBytes,
        uint seed,
        byte[] expectedDigest,
        CancellationToken cancellationToken)
    {
        var initiate = await client.InitiateMultipartUploadAsync(
            new InitiateMultipartUploadRequest { BucketName = bucket, Key = key },
            cancellationToken);
        var uploadId = initiate.UploadId;
        var parts = new List<PartETag>();
        var buffer = ArrayPool<byte>.Shared.Rent((int)Math.Min(partBytes, totalBytes));
        try
        {
            using var stream = new PatternStream(totalBytes, seed);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long offset = 0;
            var partNumber = 1;
            while (offset < totalBytes)
            {
                var partLength = (int)Math.Min(partBytes, totalBytes - offset);
                var filled = 0;
                while (filled < partLength)
                {
                    var read = await stream.ReadAsync(
                        buffer.AsMemory(filled, partLength - filled), cancellationToken);
                    if (read == 0)
                    {
                        throw new EndOfStreamException($"pattern stream ended at {offset + filled}/{totalBytes}");
                    }

                    filled += read;
                }

                hash.AppendData(buffer, 0, partLength);
                using var partStream = new MemoryStream(buffer, 0, partLength, writable: false);
                var upload = await client.UploadPartAsync(
                    new UploadPartRequest
                    {
                        BucketName = bucket,
                        Key = key,
                        UploadId = uploadId,
                        PartNumber = partNumber,
                        PartSize = partLength,
                        InputStream = partStream,
                    },
                    cancellationToken);
                parts.Add(new PartETag(partNumber, upload.ETag));
                offset += partLength;
                partNumber++;
            }

            var actualDigest = hash.GetHashAndReset();
            if (!CryptographicOperations.FixedTimeEquals(actualDigest, expectedDigest))
            {
                await AbortAsync(client, bucket, key, uploadId, cancellationToken);
                uploadId = null;
                return new MultipartOutcome(false, false, actualDigest, null, parts.Count);
            }

            var complete = await client.CompleteMultipartUploadAsync(
                new CompleteMultipartUploadRequest
                {
                    BucketName = bucket,
                    Key = key,
                    UploadId = uploadId,
                    PartETags = parts,
                },
                cancellationToken);
            uploadId = null;
            return new MultipartOutcome(true, true, actualDigest, complete.ETag, parts.Count);
        }
        finally
        {
            if (uploadId is not null)
            {
                await AbortAsync(client, bucket, key, uploadId, cancellationToken);
            }

            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task<int> AbortPartialAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        long partBytes,
        uint seed,
        CancellationToken cancellationToken)
    {
        var initiate = await client.InitiateMultipartUploadAsync(
            new InitiateMultipartUploadRequest { BucketName = bucket, Key = key },
            cancellationToken);
        var uploadId = initiate.UploadId;
        var partsUploaded = 0;
        var buffer = ArrayPool<byte>.Shared.Rent((int)partBytes);
        try
        {
            using var stream = new PatternStream(partBytes * 2, seed);
            for (var partNumber = 1; partNumber <= 2; partNumber++)
            {
                var filled = 0;
                while (filled < partBytes)
                {
                    var read = await stream.ReadAsync(
                        buffer.AsMemory(filled, (int)partBytes - filled), cancellationToken);
                    if (read == 0)
                    {
                        throw new EndOfStreamException("pattern stream ended during abort proof");
                    }

                    filled += read;
                }

                using var partStream = new MemoryStream(buffer, 0, (int)partBytes, writable: false);
                _ = await client.UploadPartAsync(
                    new UploadPartRequest
                    {
                        BucketName = bucket,
                        Key = key,
                        UploadId = uploadId,
                        PartNumber = partNumber,
                        PartSize = (int)partBytes,
                        InputStream = partStream,
                    },
                    cancellationToken);
                partsUploaded++;
            }

            await AbortAsync(client, bucket, key, uploadId, cancellationToken);
            uploadId = null;
            return partsUploaded;
        }
        finally
        {
            if (uploadId is not null)
            {
                await AbortAsync(client, bucket, key, uploadId, cancellationToken);
            }

            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static async Task AbortAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        string uploadId,
        CancellationToken cancellationToken)
    {
        try
        {
            await client.AbortMultipartUploadAsync(
                new AbortMultipartUploadRequest { BucketName = bucket, Key = key, UploadId = uploadId },
                cancellationToken);
        }
        catch (AmazonS3Exception)
        {
            // 中断清理为尽力而为；后续通过 ListMultipartUploads 与 HeadObject 验证
        }
    }

    private static async Task<(byte[] Digest, long Length)> DownloadDigestAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetObjectAsync(
            new GetObjectRequest { BucketName = bucket, Key = key },
            cancellationToken);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(1024 * 1024);
        long total = 0;
        try
        {
            while (true)
            {
                var read = await response.ResponseStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                hash.AppendData(buffer, 0, read);
                total += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return (hash.GetHashAndReset(), total);
    }

    private static async Task<int> CountMultipartUploadsAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var list = await client.ListMultipartUploadsAsync(
                new ListMultipartUploadsRequest { BucketName = bucket, Prefix = key },
                cancellationToken);
            var count = list.MultipartUploads?.Count(upload => upload.Key == key) ?? 0;
            if (count == 0)
            {
                return 0;
            }

            await Task.Delay(200, cancellationToken);
        }

        var finalList = await client.ListMultipartUploadsAsync(
            new ListMultipartUploadsRequest { BucketName = bucket, Prefix = key },
            cancellationToken);
        return finalList.MultipartUploads?.Count(upload => upload.Key == key) ?? 0;
    }

    private static async Task<bool> ObjectExistsAsync(
        IAmazonS3 client,
        string bucket,
        string key,
        CancellationToken cancellationToken)
    {
        try
        {
            _ = await client.GetObjectMetadataAsync(
                new GetObjectMetadataRequest { BucketName = bucket, Key = key }, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    private static long ReadCurrentRssBytes()
    {
        try
        {
            var vmRssLine = File.ReadLines("/proc/self/status")
                .FirstOrDefault(line => line.StartsWith("VmRSS:", StringComparison.Ordinal));
            if (vmRssLine is not null)
            {
                var parts = vmRssLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2 && long.TryParse(parts[1], out var kib))
                {
                    return kib * 1024;
                }
            }
        }
        catch (IOException)
        {
            // 非 Linux 回退到 WorkingSet64
        }

        return Process.GetCurrentProcess().WorkingSet64;
    }

    private sealed class PatternStream(long length, uint seed) : Stream
    {
        private long _position;
        private uint _state = seed == 0 ? 0x9E3779B9u : seed;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
            => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, length - _position);
            for (var i = 0; i < count; i++)
            {
                var x = _state;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                _state = x;
                buffer[i] = (byte)(x >> 24);
            }

            _position += count;
            return count;
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Read(buffer.Span));
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
