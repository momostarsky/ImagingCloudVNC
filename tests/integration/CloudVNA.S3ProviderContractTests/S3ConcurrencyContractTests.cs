using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.Objects;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>
/// CVNA-M1-T04-S03：并发覆盖与版本竞争契约测试（本地 MinIO 等价环境）。
/// 覆盖 TC-STO-010/011：并发写一次恰好一个成功、并发 If-Match 版本竞争恰好一个成功、版本固定读取在竞争下保持一致且无静默覆盖。
/// </summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T04-S03")]
public sealed class S3ConcurrencyContractTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string KmsKeyId =
        "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";
    private const string KmsAlgVersion = "aws:kms";
    private readonly AmazonS3ProviderFactory _factory = new();
    private readonly StorageObjectStore _store = new();

    [Fact]
    public async Task TcSto010_concurrent_write_once_race_allows_exactly_one_winner_and_no_silent_overwrite()
    {
        const int writers = 16;
        var profile = CreateProfile(fixture.Bucket, $"hospital-a/concurrent-sto010-{Guid.NewGuid():N}/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.NewGuid();
        var payloads = Enumerable.Range(0, writers)
            .Select(index => MakePayload(100 + index, 4096))
            .ToArray();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outcomes = new ConcurrentBag<WriteOnceOutcome>();
        var tasks = Enumerable.Range(0, writers)
            .Select(index => Task.Run(async () =>
            {
                await gate.Task;
                try
                {
                    var metadata = await _store.WriteOnceAsync(
                        profile,
                        provider,
                        objectId,
                        new MemoryStream(payloads[index]),
                        payloads[index].Length,
                        "application/dicom",
                        StorageEncryptionMode.SseKms,
                        KmsKeyId,
                        KmsAlgVersion,
                        nonce: null,
                        tag: null);
                    outcomes.Add(new WriteOnceOutcome(index, metadata, null, null));
                }
                catch (StorageObjectStoreException exception) when (exception.ErrorCode == StorageObjectStoreErrorCodes.Conflict)
                {
                    outcomes.Add(new WriteOnceOutcome(index, null, exception, null));
                }
                catch (Exception exception)
                {
                    outcomes.Add(new WriteOnceOutcome(index, null, null, exception));
                }
            }))
            .ToArray();

        gate.SetResult(true);
        await Task.WhenAll(tasks);

        var unexpected = outcomes.Where(outcome => outcome.Unexpected is not null).ToArray();
        Assert.True(
            unexpected.Length == 0,
            "出现非预期异常：" + string.Join("; ", unexpected.Select(item => $"{item.Unexpected!.GetType().Name}: {item.Unexpected.Message}")));
        var winners = outcomes.Where(outcome => outcome.Metadata is not null).ToArray();
        var conflicts = outcomes.Where(outcome => outcome.Conflict is not null).ToArray();
        Assert.Single(winners);
        Assert.Equal(writers - 1, conflicts.Length);
        Assert.All(conflicts, conflict =>
        {
            Assert.Equal(StorageObjectStoreErrorCodes.Conflict, conflict.Conflict!.ErrorCode);
            var providerError = Assert.IsType<S3ProviderException>(conflict.Conflict.InnerException);
            Assert.Equal(S3ErrorCategory.Conflict, providerError.Category);
            Assert.False(providerError.IsRetryable);
            Assert.Contains(providerError.StatusCode, new int?[] { 409, 412 });
        });

        var winner = winners[0];
        var winnerPayload = payloads[winner.Index];
        var winnerMetadata = winner.Metadata!;
        var relativeKey = winnerMetadata.ObjectKey[profile.KeyPrefix.Length..];
        Assert.Equal(StorageObjectVersionIds.InternalFixedV1, winnerMetadata.ObjectVersionId);
        Assert.Equal(winnerPayload.Length, winnerMetadata.ByteSize);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(winnerPayload)), winnerMetadata.Sha256);
        Assert.NotEqual(winnerMetadata.Sha256, winnerMetadata.ETag);

        var head = await provider.HeadAsync(relativeKey);
        Assert.NotNull(head);
        Assert.Equal(winnerMetadata.ETag, head!.ETag);
        Assert.Equal(winnerPayload.Length, head.ContentLength);

        await using (var read = await _store.OpenFixedVersionAsync(winnerMetadata, provider))
        {
            Assert.NotNull(read);
            var stored = await ReadAllBytesAsync(read!.Content);
            Assert.True(read.IntegrityVerified);
            Assert.Equal(winnerPayload, stored);
            Assert.Equal(winnerMetadata.Sha256, Convert.ToHexStringLower(SHA256.HashData(stored)));
        }

        var sentinel = MakePayload(9999, 4096);
        var overwrite = await Assert.ThrowsAsync<StorageObjectStoreException>(() => _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(sentinel),
            sentinel.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null));
        Assert.Equal(StorageObjectStoreErrorCodes.Conflict, overwrite.ErrorCode);
        var headAfterConflict = await provider.HeadAsync(relativeKey);
        Assert.NotNull(headAfterConflict);
        Assert.Equal(winnerMetadata.ETag, headAfterConflict!.ETag);
        Assert.Equal(winnerPayload.Length, headAfterConflict.ContentLength);

        await using (var readAfterConflict = await _store.OpenFixedVersionAsync(winnerMetadata, provider))
        {
            Assert.NotNull(readAfterConflict);
            var stored = await ReadAllBytesAsync(readAfterConflict!.Content);
            Assert.True(readAfterConflict.IntegrityVerified);
            Assert.Equal(winnerPayload, stored);
        }

        output.WriteLine(
            $"TC_STO_010_CONCURRENT_WRITE_ONCE=PASS writers={writers} winners=1 conflicts={writers - 1} unexpected=0 " +
            $"winner_sha256={winnerMetadata.Sha256} winner_etag={winnerMetadata.ETag} " +
            $"integrity_verified=true silent_overwrite=0 original_preserved=true");
    }

    [Fact]
    public async Task TcSto010_concurrent_versioned_if_match_race_allows_single_v2_and_preserves_v1()
    {
        const int writers = 16;
        var bucket = await CreateVersionedBucketAsync();
        var profile = CreateProfile(bucket, "hospital-a/concurrent-versioned/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.NewGuid();
        var v1Payload = MakePayload(1, 2048);
        var v1Metadata = await _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(v1Payload),
            v1Payload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null);
        Assert.False(StorageObjectVersionIds.IsInternalFixed(v1Metadata.ObjectVersionId));
        var relativeKey = v1Metadata.ObjectKey[profile.KeyPrefix.Length..];

        var payloads = Enumerable.Range(0, writers)
            .Select(index => MakePayload(200 + index, 4096))
            .ToArray();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outcomes = new ConcurrentBag<VersionRaceOutcome>();
        var tasks = Enumerable.Range(0, writers)
            .Select(index => Task.Run(async () =>
            {
                await gate.Task;
                try
                {
                    var put = await provider.PutAsync(new S3PutRequest(
                        relativeKey,
                        new MemoryStream(payloads[index]),
                        payloads[index].Length,
                        "application/dicom",
                        conditions: S3WriteConditions.IfMatchETag(v1Metadata.ETag)));
                    outcomes.Add(new VersionRaceOutcome(index, put, null, null));
                }
                catch (S3ProviderException exception) when (exception.Category == S3ErrorCategory.Conflict)
                {
                    outcomes.Add(new VersionRaceOutcome(index, null, exception, null));
                }
                catch (Exception exception)
                {
                    outcomes.Add(new VersionRaceOutcome(index, null, null, exception));
                }
            }))
            .ToArray();

        gate.SetResult(true);
        await Task.WhenAll(tasks);

        var unexpected = outcomes.Where(outcome => outcome.Unexpected is not null).ToArray();
        Assert.True(
            unexpected.Length == 0,
            "出现非预期异常：" + string.Join("; ", unexpected.Select(item => $"{item.Unexpected!.GetType().Name}: {item.Unexpected.Message}")));
        var winners = outcomes.Where(outcome => outcome.Put is not null).ToArray();
        var conflicts = outcomes.Where(outcome => outcome.Conflict is not null).ToArray();
        Assert.Single(winners);
        Assert.Equal(writers - 1, conflicts.Length);
        Assert.All(conflicts, conflict =>
        {
            Assert.Equal(S3ErrorCategory.Conflict, conflict.Conflict!.Category);
            Assert.False(conflict.Conflict.IsRetryable);
            Assert.Contains(conflict.Conflict.StatusCode, new int?[] { 409, 412 });
        });

        var winner = winners[0];
        var winnerPayload = payloads[winner.Index];
        var winnerPut = winner.Put!;
        Assert.NotEqual(v1Metadata.ObjectVersionId, winnerPut.VersionId);
        Assert.NotEqual(v1Metadata.ETag, winnerPut.ETag);
        Assert.False(string.IsNullOrWhiteSpace(winnerPut.VersionId));

        var latest = await provider.HeadAsync(relativeKey);
        Assert.NotNull(latest);
        Assert.Equal(winnerPut.ETag, latest!.ETag);
        Assert.Equal(winnerPayload.Length, latest.ContentLength);

        var stale = await Assert.ThrowsAsync<S3ProviderException>(() => provider.PutAsync(new S3PutRequest(
            relativeKey,
            new MemoryStream(MakePayload(9999, 4096)),
            4096,
            "application/dicom",
            conditions: S3WriteConditions.IfMatchETag(v1Metadata.ETag))));
        Assert.Equal(S3ErrorCategory.Conflict, stale.Category);
        Assert.False(stale.IsRetryable);

        var v2Metadata = StorageObject.Create(
            profile,
            objectId,
            winnerPut.VersionId!,
            winnerPayload.Length,
            Convert.ToHexStringLower(SHA256.HashData(winnerPayload)),
            winnerPut.ETag!,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero));

        await using (var v1Read = await _store.OpenFixedVersionAsync(v1Metadata, provider))
        {
            Assert.NotNull(v1Read);
            var stored = await ReadAllBytesAsync(v1Read!.Content);
            Assert.True(v1Read.IntegrityVerified);
            Assert.Equal(v1Payload, stored);
            Assert.Equal(v1Metadata.ObjectVersionId, v1Read.Info.VersionId);
        }

        await using (var v2Read = await _store.OpenFixedVersionAsync(v2Metadata, provider))
        {
            Assert.NotNull(v2Read);
            var stored = await ReadAllBytesAsync(v2Read!.Content);
            Assert.True(v2Read.IntegrityVerified);
            Assert.Equal(winnerPayload, stored);
            Assert.Equal(winnerPut.VersionId, v2Read.Info.VersionId);
        }

        output.WriteLine(
            $"TC_STO_010_CONCURRENT_VERSION_RACE=PASS writers={writers} winners=1 conflicts={writers - 1} unexpected=0 " +
            $"v1_version={v1Metadata.ObjectVersionId} v1_etag={v1Metadata.ETag} " +
            $"v2_version={winnerPut.VersionId} v2_etag={winnerPut.ETag} " +
            $"stale_conflict_status={stale.StatusCode} v1_preserved=true v2_integrity_verified=true silent_overwrite=0");
    }

    [Fact]
    public async Task TcSto011_concurrent_fixed_version_reads_remain_consistent_during_version_race()
    {
        const int readers = 8;
        const int iterations = 10;
        const int writers = 8;
        var bucket = await CreateVersionedBucketAsync();
        var profile = CreateProfile(bucket, "hospital-a/concurrent-read-write/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.NewGuid();
        var v1Payload = MakePayload(3, 8192);
        var v1Metadata = await _store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(v1Payload),
            v1Payload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null);
        var relativeKey = v1Metadata.ObjectKey[profile.KeyPrefix.Length..];

        var payloads = Enumerable.Range(0, writers)
            .Select(index => MakePayload(300 + index, 4096))
            .ToArray();
        const int handshakePrefixBytes = 1024;
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var readBeforeCommit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var v2Committed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handshakeInterleaved = false;
        var readCount = 0;
        var mismatches = 0;
        var integrityFailures = 0;
        var readerErrors = new ConcurrentBag<string>();
        var readerTasks = Enumerable.Range(0, readers)
            .Select(_ => Task.Run(async () =>
            {
                await gate.Task;
                for (var iteration = 0; iteration < iterations; iteration++)
                {
                    try
                    {
                        await using var read = await _store.OpenFixedVersionAsync(v1Metadata, provider);
                        if (read is null)
                        {
                            Interlocked.Increment(ref mismatches);
                            continue;
                        }

                        var bytes = await ReadAllBytesAsync(read.Content);
                        if (!read.IntegrityVerified)
                        {
                            Interlocked.Increment(ref integrityFailures);
                        }

                        if (!bytes.AsSpan().SequenceEqual(v1Payload))
                        {
                            Interlocked.Increment(ref mismatches);
                        }

                        Interlocked.Increment(ref readCount);
                    }
                    catch (Exception exception)
                    {
                        readerErrors.Add($"{exception.GetType().Name}: {exception.Message}");
                    }
                }
            }))
            .ToArray();
        var writerOutcomes = new ConcurrentBag<VersionRaceOutcome>();
        var writerTasks = Enumerable.Range(0, writers)
            .Select(index => Task.Run(async () =>
            {
                await gate.Task;
                try
                {
                    var put = await provider.PutAsync(new S3PutRequest(
                        relativeKey,
                        new MemoryStream(payloads[index]),
                        payloads[index].Length,
                        "application/dicom",
                        conditions: S3WriteConditions.IfMatchETag(v1Metadata.ETag)));
                    v2Committed.TrySetResult(true);
                    writerOutcomes.Add(new VersionRaceOutcome(index, put, null, null));
                }
                catch (S3ProviderException exception) when (exception.Category == S3ErrorCategory.Conflict)
                {
                    writerOutcomes.Add(new VersionRaceOutcome(index, null, exception, null));
                }
                catch (Exception exception)
                {
                    writerOutcomes.Add(new VersionRaceOutcome(index, null, null, exception));
                }
            }))
            .ToArray();
        var handshakeReaderTask = Task.Run(async () =>
        {
            await using var read = await _store.OpenFixedVersionAsync(v1Metadata, provider);
            Assert.NotNull(read);
            var prefix = await ReadPrefixAsync(read!.Content, handshakePrefixBytes);
            Assert.Equal(handshakePrefixBytes, prefix.Length);
            Assert.True(prefix.AsSpan().SequenceEqual(v1Payload.AsSpan(0, handshakePrefixBytes)));
            Assert.False(read.IntegrityVerified);
            readBeforeCommit.TrySetResult(true);
            await v2Committed.Task.WaitAsync(TimeSpan.FromSeconds(20));
            var latestDuringRead = await provider.HeadAsync(relativeKey);
            Assert.NotNull(latestDuringRead);
            Assert.NotEqual(v1Metadata.ETag, latestDuringRead!.ETag);
            Assert.Equal(4096, latestDuringRead.ContentLength);
            var tail = await ReadAllBytesAsync(read.Content);
            Assert.True(read.IntegrityVerified);
            Assert.Equal(v1Payload, prefix.Concat(tail).ToArray());
            handshakeInterleaved = true;
        });

        await readBeforeCommit.Task.WaitAsync(TimeSpan.FromSeconds(20));
        gate.SetResult(true);
        await Task.WhenAll(readerTasks);
        await Task.WhenAll(writerTasks);
        await handshakeReaderTask;

        Assert.True(handshakeInterleaved);
        Assert.Empty(readerErrors);
        Assert.Equal(readers * iterations, readCount);
        Assert.Equal(0, mismatches);
        Assert.Equal(0, integrityFailures);

        var writerUnexpected = writerOutcomes.Where(outcome => outcome.Unexpected is not null).ToArray();
        Assert.True(
            writerUnexpected.Length == 0,
            "出现非预期写入异常：" + string.Join("; ", writerUnexpected.Select(item => $"{item.Unexpected!.GetType().Name}: {item.Unexpected.Message}")));
        var winners = writerOutcomes.Where(outcome => outcome.Put is not null).ToArray();
        var conflicts = writerOutcomes.Where(outcome => outcome.Conflict is not null).ToArray();
        Assert.Single(winners);
        Assert.Equal(writers - 1, conflicts.Length);

        var winner = winners[0];
        var winnerPayload = payloads[winner.Index];
        var winnerPut = winner.Put!;
        var v2Metadata = StorageObject.Create(
            profile,
            objectId,
            winnerPut.VersionId!,
            winnerPayload.Length,
            Convert.ToHexStringLower(SHA256.HashData(winnerPayload)),
            winnerPut.ETag!,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 9, 1, 0, TimeSpan.Zero));

        await using (var v1Read = await _store.OpenFixedVersionAsync(v1Metadata, provider))
        {
            Assert.NotNull(v1Read);
            var stored = await ReadAllBytesAsync(v1Read!.Content);
            Assert.True(v1Read.IntegrityVerified);
            Assert.Equal(v1Payload, stored);
        }

        await using (var v2Read = await _store.OpenFixedVersionAsync(v2Metadata, provider))
        {
            Assert.NotNull(v2Read);
            var stored = await ReadAllBytesAsync(v2Read!.Content);
            Assert.True(v2Read.IntegrityVerified);
            Assert.Equal(winnerPayload, stored);
        }

        output.WriteLine(
            $"TC_STO_011_CONCURRENT_FIXED_READ=PASS readers={readers} iterations={iterations} reads={readCount} " +
            $"mismatches=0 integrity_failures=0 reader_errors=0 writers={writers} winners=1 conflicts={writers - 1} " +
            $"handshake_interleaved=true handshake_prefix_bytes={handshakePrefixBytes} " +
            $"v1_version={v1Metadata.ObjectVersionId} v2_version={winnerPut.VersionId} torn_reads=0");
    }

    [Fact]
    public async Task TcSto010_concurrent_multipart_write_once_race_allows_exactly_one_winner()
    {
        const int writers = 4;
        const int payloadSize = 5 * 1024 * 1024 + 2048;
        var profile = CreateProfile(fixture.Bucket, $"hospital-a/concurrent-mp-{Guid.NewGuid():N}/");
        await using var provider = CreateProvider(profile);
        var objectId = Guid.NewGuid();
        var relativeKey = $"tenants/{TenantId:D}/objects/{objectId:D}";
        var payloads = Enumerable.Range(0, writers)
            .Select(index => MakePayload(400 + index, payloadSize))
            .ToArray();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outcomes = new ConcurrentBag<MultipartRaceOutcome>();
        var tasks = Enumerable.Range(0, writers)
            .Select(index => Task.Run(async () =>
            {
                await gate.Task;
                try
                {
                    using var source = new MemoryStream(payloads[index], writable: false);
                    var put = await provider.PutMultipartAsync(new S3MultipartPutRequest(
                        relativeKey,
                        source,
                        S3MultipartConstraints.MinPartSizeBytes,
                        "application/dicom",
                        conditions: S3WriteConditions.WriteOnce));
                    outcomes.Add(new MultipartRaceOutcome(index, put, null, null));
                }
                catch (S3ProviderException exception) when (exception.Category == S3ErrorCategory.Conflict)
                {
                    outcomes.Add(new MultipartRaceOutcome(index, null, exception, null));
                }
                catch (Exception exception)
                {
                    outcomes.Add(new MultipartRaceOutcome(index, null, null, exception));
                }
            }))
            .ToArray();

        gate.SetResult(true);
        await Task.WhenAll(tasks);

        var unexpected = outcomes.Where(outcome => outcome.Unexpected is not null).ToArray();
        Assert.True(
            unexpected.Length == 0,
            "出现非预期 Multipart 异常：" + string.Join("; ", unexpected.Select(item => $"{item.Unexpected!.GetType().Name}: {item.Unexpected.Message}")));
        var winners = outcomes.Where(outcome => outcome.Put is not null).ToArray();
        var conflicts = outcomes.Where(outcome => outcome.Conflict is not null).ToArray();
        Assert.Single(winners);
        Assert.Equal(writers - 1, conflicts.Length);
        Assert.All(conflicts, conflict =>
        {
            Assert.False(conflict.Conflict!.IsRetryable);
            Assert.Contains(conflict.Conflict.StatusCode, new int?[] { 409, 412 });
        });

        var winner = winners[0];
        var winnerPayload = payloads[winner.Index];
        var winnerPut = winner.Put!;
        Assert.Matches("^[0-9A-Fa-f]{32}-2\\z", winnerPut.ETag);
        var head = await provider.HeadAsync(relativeKey);
        Assert.NotNull(head);
        Assert.Equal(winnerPut.ETag, head!.ETag);
        Assert.Equal(payloadSize, head.ContentLength);

        var metadata = StorageObject.Create(
            profile,
            objectId,
            StorageObjectVersionIds.InternalFixedV1,
            winnerPayload.Length,
            Convert.ToHexStringLower(SHA256.HashData(winnerPayload)),
            winnerPut.ETag!,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            KmsAlgVersion,
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 9, 2, 0, TimeSpan.Zero));
        await using (var read = await _store.OpenFixedVersionAsync(metadata, provider))
        {
            Assert.NotNull(read);
            var stored = await ReadAllBytesAsync(read!.Content);
            Assert.True(read.IntegrityVerified);
            Assert.Equal(winnerPayload, stored);
            Assert.Equal(metadata.Sha256, Convert.ToHexStringLower(SHA256.HashData(stored)));
            Assert.NotEqual(metadata.Sha256, metadata.ETag);
        }

        output.WriteLine(
            $"TC_STO_010_CONCURRENT_MULTIPART_WRITE_ONCE=PASS writers={writers} winners=1 conflicts={writers - 1} unexpected=0 " +
            $"etag={winnerPut.ETag} bytes={payloadSize} integrity_verified=true silent_overwrite=0 original_preserved=true");
    }

    private async Task<string> CreateVersionedBucketAsync()
    {
        var bucket = $"cvna-conc-{Guid.NewGuid():N}"[..30];
        using var client = fixture.CreateClient();
        await client.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        await client.PutBucketVersioningAsync(new PutBucketVersioningRequest
        {
            BucketName = bucket,
            VersioningConfig = new S3BucketVersioningConfig { Status = VersionStatus.Enabled },
        });
        return bucket;
    }

    private IS3Provider CreateProvider(StorageProfile profile) =>
        _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));

    private StorageProfile CreateProfile(string bucket, string keyPrefix) =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "concurrency-profile",
            StorageProviderType.S3,
            fixture.Endpoint,
            fixture.Region,
            bucket,
            keyPrefix,
            "env://CLOUDVNA_S3_TEST_SECRET_REF",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);

    private static byte[] MakePayload(int seed, int size)
    {
        var bytes = new byte[size];
        new Random(8000 + seed).NextBytes(bytes);
        var prefix = Encoding.UTF8.GetBytes($"concurrent-writer-{seed:D4}:");
        prefix.CopyTo(bytes, 0);
        return bytes;
    }

    private static async Task<byte[]> ReadAllBytesAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }

    private static async Task<byte[]> ReadPrefixAsync(Stream stream, int count)
    {
        var buffer = new byte[count];
        var total = 0;
        while (total < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, count - total));
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total == count ? buffer : buffer[..total];
    }

    private sealed record WriteOnceOutcome(
        int Index,
        StorageObject? Metadata,
        StorageObjectStoreException? Conflict,
        Exception? Unexpected);

    private sealed record VersionRaceOutcome(
        int Index,
        S3PutResult? Put,
        S3ProviderException? Conflict,
        Exception? Unexpected);

    private sealed record MultipartRaceOutcome(
        int Index,
        S3PutResult? Put,
        S3ProviderException? Conflict,
        Exception? Unexpected);
}
