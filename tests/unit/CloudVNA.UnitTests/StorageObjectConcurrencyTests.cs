using System.Security.Cryptography;
using System.Text;
using CloudVNA.Modules.Storage.Application.Objects;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>
/// CVNA-M1-T04-S03：并发覆盖与版本竞争单元测试（TC-STO-010/011）。
/// 验证条件写竞争恰好一个成功、失败方得到稳定冲突错误、已提交字节不被静默覆盖、固定版本读取在版本竞争下保持一致。
/// </summary>
[Trait("Requirement", "CVNA-M1-T04-S03")]
public sealed class StorageObjectConcurrencyTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private const string KmsKeyId =
        "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";

    [Fact]
    public async Task Concurrent_write_once_same_object_allows_exactly_one_winner_and_no_silent_overwrite()
    {
        const int writers = 24;
        const int rounds = 3;
        var store = new StorageObjectStore();

        for (var round = 0; round < rounds; round++)
        {
            var provider = new ConcurrentFakeS3Provider(versioned: false);
            var profile = CreateProfile();
            var objectId = Guid.NewGuid();
            var payloads = Enumerable.Range(0, writers)
                .Select(index => MakePayload(round * 100 + index, 4096))
                .ToArray();
            var relativeKey = RelativeKey(objectId);
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var tasks = Enumerable.Range(0, writers)
                .Select(index => Task.Run(async () =>
                {
                    await gate.Task;
                    try
                    {
                        var metadata = await store.WriteOnceAsync(
                            profile,
                            provider,
                            objectId,
                            new MemoryStream(payloads[index]),
                            payloads[index].Length,
                            "application/dicom",
                            StorageEncryptionMode.SseKms,
                            KmsKeyId,
                            "aws:kms",
                            nonce: null,
                            tag: null);
                        return (Index: index, Metadata: metadata, Error: (StorageObjectStoreException?)null);
                    }
                    catch (StorageObjectStoreException exception)
                    {
                        return (Index: index, Metadata: (StorageObject?)null, Error: exception);
                    }
                }))
                .ToArray();

            gate.SetResult(true);
            var results = await Task.WhenAll(tasks);
            var winners = results.Where(result => result.Metadata is not null).ToArray();
            var conflicts = results.Where(result => result.Error is not null).ToArray();

            Assert.Single(winners);
            Assert.Equal(writers - 1, conflicts.Length);
            Assert.All(conflicts, conflict =>
            {
                Assert.Equal(StorageObjectStoreErrorCodes.Conflict, conflict.Error!.ErrorCode);
                var providerError = Assert.IsType<S3ProviderException>(conflict.Error.InnerException);
                Assert.Equal(S3ErrorCategory.Conflict, providerError.Category);
                Assert.False(providerError.IsRetryable);
                Assert.Equal(412, providerError.StatusCode);
            });
            Assert.Equal(1, provider.CommittedWrites);

            var winner = winners[0];
            var winnerPayload = payloads[winner.Index];
            var winnerMetadata = winner.Metadata!;
            Assert.Equal(winnerPayload, provider.LatestBytes(relativeKey));
            Assert.Equal(winnerMetadata.ETag, provider.LatestETag(relativeKey));
            Assert.Equal(winnerMetadata.Sha256, Convert.ToHexStringLower(SHA256.HashData(provider.LatestBytes(relativeKey))));
            Assert.Equal(StorageObjectVersionIds.InternalFixedV1, winnerMetadata.ObjectVersionId);

            await using (var read = await store.OpenFixedVersionAsync(winnerMetadata, provider))
            {
                Assert.NotNull(read);
                var stored = await ReadAllBytesAsync(read!.Content);
                Assert.True(read.IntegrityVerified);
                Assert.Equal(winnerPayload, stored);
            }

            var sentinel = MakePayload(9999, 4096);
            var overwrite = await Assert.ThrowsAsync<StorageObjectStoreException>(() => store.WriteOnceAsync(
                profile,
                provider,
                objectId,
                new MemoryStream(sentinel),
                sentinel.Length,
                "application/dicom",
                StorageEncryptionMode.SseKms,
                KmsKeyId,
                "aws:kms",
                nonce: null,
                tag: null));
            Assert.Equal(StorageObjectStoreErrorCodes.Conflict, overwrite.ErrorCode);
            Assert.Equal(winnerPayload, provider.LatestBytes(relativeKey));
            Assert.Equal(winnerMetadata.ETag, provider.LatestETag(relativeKey));
        }
    }

    [Fact]
    public async Task Concurrent_versioned_if_match_updates_allow_exactly_one_v2_and_preserve_v1()
    {
        const int writers = 24;
        var store = new StorageObjectStore();
        var provider = new ConcurrentFakeS3Provider(versioned: true);
        var profile = CreateProfile();
        var objectId = Guid.NewGuid();
        var relativeKey = RelativeKey(objectId);
        var v1Payload = MakePayload(1, 2048);
        var v1Metadata = await store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(v1Payload),
            v1Payload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null);
        Assert.Equal("v-1", v1Metadata.ObjectVersionId);
        Assert.False(StorageObjectVersionIds.IsInternalFixed(v1Metadata.ObjectVersionId));

        var payloads = Enumerable.Range(0, writers)
            .Select(index => MakePayload(200 + index, 4096))
            .ToArray();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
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
                    return (Index: index, Put: put, Error: (S3ProviderException?)null);
                }
                catch (S3ProviderException exception)
                {
                    return (Index: index, Put: (S3PutResult?)null, Error: exception);
                }
            }))
            .ToArray();

        gate.SetResult(true);
        var results = await Task.WhenAll(tasks);
        var winners = results.Where(result => result.Put is not null).ToArray();
        var conflicts = results.Where(result => result.Error is not null).ToArray();

        Assert.Single(winners);
        Assert.Equal(writers - 1, conflicts.Length);
        Assert.All(conflicts, conflict =>
        {
            Assert.Equal(S3ErrorCategory.Conflict, conflict.Error!.Category);
            Assert.False(conflict.Error.IsRetryable);
            Assert.Equal(412, conflict.Error.StatusCode);
        });
        Assert.Equal(2, provider.CommittedWrites);

        var winnerPayload = payloads[winners[0].Index];
        var winnerPut = winners[0].Put!;
        Assert.Equal("v-2", winnerPut.VersionId);
        Assert.NotEqual(v1Metadata.ObjectVersionId, winnerPut.VersionId);
        Assert.Equal(winnerPut.ETag, provider.LatestETag(relativeKey));
        Assert.Equal(winnerPayload, provider.LatestBytes(relativeKey));

        var stale = await Assert.ThrowsAsync<S3ProviderException>(() => provider.PutAsync(new S3PutRequest(
            relativeKey,
            new MemoryStream(MakePayload(9999, 4096)),
            4096,
            "application/dicom",
            conditions: S3WriteConditions.IfMatchETag(v1Metadata.ETag))));
        Assert.Equal(S3ErrorCategory.Conflict, stale.Category);
        Assert.Equal(2, provider.CommittedWrites);

        var v2Metadata = StorageObject.Create(
            profile,
            objectId,
            winnerPut.VersionId!,
            winnerPayload.Length,
            Convert.ToHexStringLower(SHA256.HashData(winnerPayload)),
            winnerPut.ETag!,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero));

        await using (var v1Read = await store.OpenFixedVersionAsync(v1Metadata, provider))
        {
            Assert.NotNull(v1Read);
            var stored = await ReadAllBytesAsync(v1Read!.Content);
            Assert.True(v1Read.IntegrityVerified);
            Assert.Equal(v1Payload, stored);
            Assert.Equal("v-1", v1Read.Info.VersionId);
        }

        await using (var v2Read = await store.OpenFixedVersionAsync(v2Metadata, provider))
        {
            Assert.NotNull(v2Read);
            var stored = await ReadAllBytesAsync(v2Read!.Content);
            Assert.True(v2Read.IntegrityVerified);
            Assert.Equal(winnerPayload, stored);
            Assert.Equal("v-2", v2Read.Info.VersionId);
        }
    }

    [Fact]
    public async Task Concurrent_fixed_version_reads_stay_consistent_while_version_race_commits_v2()
    {
        const int readers = 8;
        const int iterations = 10;
        const int writers = 8;
        var store = new StorageObjectStore();
        var provider = new ConcurrentFakeS3Provider(versioned: true);
        var profile = CreateProfile();
        var objectId = Guid.NewGuid();
        var relativeKey = RelativeKey(objectId);
        var v1Payload = MakePayload(3, 8192);
        var v1Metadata = await store.WriteOnceAsync(
            profile,
            provider,
            objectId,
            new MemoryStream(v1Payload),
            v1Payload.Length,
            "application/dicom",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null);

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
        var readerTasks = Enumerable.Range(0, readers)
            .Select(_ => Task.Run(async () =>
            {
                await gate.Task;
                for (var iteration = 0; iteration < iterations; iteration++)
                {
                    try
                    {
                        await using var read = await store.OpenFixedVersionAsync(v1Metadata, provider);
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
                    catch
                    {
                        Interlocked.Increment(ref mismatches);
                    }
                }
            }))
            .ToArray();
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
                    return (Index: index, Put: put, Error: (S3ProviderException?)null);
                }
                catch (S3ProviderException exception)
                {
                    return (Index: index, Put: (S3PutResult?)null, Error: exception);
                }
            }))
            .ToArray();
        var handshakeReaderTask = Task.Run(async () =>
        {
            await using var read = await store.OpenFixedVersionAsync(v1Metadata, provider);
            Assert.NotNull(read);
            var prefix = await ReadPrefixAsync(read!.Content, handshakePrefixBytes);
            Assert.Equal(handshakePrefixBytes, prefix.Length);
            Assert.True(prefix.AsSpan().SequenceEqual(v1Payload.AsSpan(0, handshakePrefixBytes)));
            Assert.False(read.IntegrityVerified);
            readBeforeCommit.TrySetResult(true);
            await v2Committed.Task.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.NotEqual(v1Metadata.ETag, provider.LatestETag(relativeKey));
            var tail = await ReadAllBytesAsync(read.Content);
            Assert.True(read.IntegrityVerified);
            Assert.Equal(v1Payload, prefix.Concat(tail).ToArray());
            handshakeInterleaved = true;
        });

        await readBeforeCommit.Task.WaitAsync(TimeSpan.FromSeconds(20));
        gate.SetResult(true);
        await Task.WhenAll(readerTasks);
        var writerResults = await Task.WhenAll(writerTasks);
        await handshakeReaderTask;
        var winners = writerResults.Where(result => result.Put is not null).ToArray();
        var conflicts = writerResults.Where(result => result.Error is not null).ToArray();

        Assert.True(handshakeInterleaved);
        Assert.Equal(readers * iterations, readCount);
        Assert.Equal(0, mismatches);
        Assert.Equal(0, integrityFailures);
        Assert.Single(winners);
        Assert.Equal(writers - 1, conflicts.Length);
        Assert.All(conflicts, conflict => Assert.Equal(S3ErrorCategory.Conflict, conflict.Error!.Category));
        Assert.Equal(2, provider.CommittedWrites);

        var winnerPayload = payloads[winners[0].Index];
        var winnerPut = winners[0].Put!;
        var v2Metadata = StorageObject.Create(
            profile,
            objectId,
            winnerPut.VersionId!,
            winnerPayload.Length,
            Convert.ToHexStringLower(SHA256.HashData(winnerPayload)),
            winnerPut.ETag!,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "aws:kms",
            nonce: null,
            tag: null,
            new DateTimeOffset(2027, 1, 1, 9, 1, 0, TimeSpan.Zero));

        await using (var v1Read = await store.OpenFixedVersionAsync(v1Metadata, provider))
        {
            Assert.NotNull(v1Read);
            var stored = await ReadAllBytesAsync(v1Read!.Content);
            Assert.True(v1Read.IntegrityVerified);
            Assert.Equal(v1Payload, stored);
        }

        await using (var v2Read = await store.OpenFixedVersionAsync(v2Metadata, provider))
        {
            Assert.NotNull(v2Read);
            var stored = await ReadAllBytesAsync(v2Read!.Content);
            Assert.True(v2Read.IntegrityVerified);
            Assert.Equal(winnerPayload, stored);
        }
    }

    [Fact]
    public async Task Concurrent_write_once_across_multiple_keys_has_one_winner_per_key_without_cross_key_conflicts()
    {
        const int keyCount = 8;
        const int writersPerKey = 6;
        var store = new StorageObjectStore();
        var provider = new ConcurrentFakeS3Provider(versioned: false);
        var profile = CreateProfile();
        var objectIds = Enumerable.Range(0, keyCount).Select(_ => Guid.NewGuid()).ToArray();
        var payloads = Enumerable.Range(0, keyCount)
            .Select(keyIndex => Enumerable.Range(0, writersPerKey)
                .Select(writerIndex => MakePayload(keyIndex * 10 + writerIndex, 1024))
                .ToArray())
            .ToArray();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = Enumerable.Range(0, keyCount)
            .SelectMany(keyIndex => Enumerable.Range(0, writersPerKey)
                .Select(writerIndex => Task.Run(async () =>
                {
                    await gate.Task;
                    try
                    {
                        var metadata = await store.WriteOnceAsync(
                            profile,
                            provider,
                            objectIds[keyIndex],
                            new MemoryStream(payloads[keyIndex][writerIndex]),
                            payloads[keyIndex][writerIndex].Length,
                            "application/dicom",
                            StorageEncryptionMode.SseKms,
                            KmsKeyId,
                            "aws:kms",
                            nonce: null,
                            tag: null);
                        return (KeyIndex: keyIndex, WriterIndex: writerIndex, Metadata: metadata, Error: (StorageObjectStoreException?)null);
                    }
                    catch (StorageObjectStoreException exception)
                    {
                        return (KeyIndex: keyIndex, WriterIndex: writerIndex, Metadata: (StorageObject?)null, Error: exception);
                    }
                })))
            .ToArray();

        gate.SetResult(true);
        var results = await Task.WhenAll(tasks);
        Assert.Equal(keyCount * writersPerKey, results.Length);
        Assert.Equal(keyCount, provider.CommittedWrites);

        for (var keyIndex = 0; keyIndex < keyCount; keyIndex++)
        {
            var keyResults = results.Where(result => result.KeyIndex == keyIndex).ToArray();
            var winners = keyResults.Where(result => result.Metadata is not null).ToArray();
            var conflicts = keyResults.Where(result => result.Error is not null).ToArray();
            Assert.Single(winners);
            Assert.Equal(writersPerKey - 1, conflicts.Length);
            Assert.All(conflicts, conflict => Assert.Equal(StorageObjectStoreErrorCodes.Conflict, conflict.Error!.ErrorCode));

            var winner = winners[0];
            var winnerPayload = payloads[keyIndex][winner.WriterIndex];
            var relativeKey = RelativeKey(objectIds[keyIndex]);
            Assert.Equal(winnerPayload, provider.LatestBytes(relativeKey));
            Assert.Equal(winner.Metadata!.Sha256, Convert.ToHexStringLower(SHA256.HashData(provider.LatestBytes(relativeKey))));
            Assert.Equal(winner.Metadata.ETag, provider.LatestETag(relativeKey));
        }
    }

    private static byte[] MakePayload(int seed, int size)
    {
        var bytes = new byte[size];
        new Random(7000 + seed).NextBytes(bytes);
        var prefix = Encoding.UTF8.GetBytes($"writer-{seed:D4}:");
        prefix.CopyTo(bytes, 0);
        return bytes;
    }

    private static string RelativeKey(Guid objectId) => $"tenants/{TenantId:D}/objects/{objectId:D}";

    private static StorageProfile CreateProfile() =>
        StorageProfile.Create(
            TenantId,
            ProfileId,
            "concurrency-primary",
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            "cvna-e1-primary",
            "hospital-a/prod/",
            "vault://kv/cvna/storage",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);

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

    /// <summary>
    /// 线程安全的 S3 Provider 内存替身：条件判定与提交在同一锁内原子完成（模拟 S3 条件写原子语义），
    /// 支持版本化/未版本化与 If-Match/If-None-Match: * 冲突（412）。
    /// </summary>
    private sealed class ConcurrentFakeS3Provider(bool versioned) : IS3Provider
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, List<StoredVersion>> _versions = new(StringComparer.Ordinal);
        private int _etagCounter;
        private int _versionCounter;
        private int _committedWrites;

        public string BucketName => "cvna-e1-primary";

        public int CommittedWrites
        {
            get
            {
                lock (_gate)
                {
                    return _committedWrites;
                }
            }
        }

        public Task<S3PutResult> PutAsync(S3PutRequest request, CancellationToken cancellationToken = default)
        {
            return PutCoreAsync(request, cancellationToken);
        }

        public Task<S3ObjectContent?> GetAsync(
            string objectKey,
            string? versionId = null,
            CancellationToken cancellationToken = default)
        {
            StoredVersion? found;
            string? resolvedVersionId;
            lock (_gate)
            {
                found = FindVersionLocked(objectKey, versionId);
                resolvedVersionId = found?.VersionId;
                if (found is not null)
                {
                    found = new StoredVersion(found.Bytes.ToArray(), found.ETag, found.VersionId);
                }
            }

            if (found is null)
            {
                return Task.FromResult<S3ObjectContent?>(null);
            }

            var content = new MemoryStream(found.Bytes, writable: false);
            return Task.FromResult<S3ObjectContent?>(new S3ObjectContent(
                new S3ObjectInfo(
                    objectKey,
                    found.Bytes.Length,
                    found.ETag,
                    "application/dicom",
                    resolvedVersionId,
                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)),
                content,
                () =>
                {
                    content.Dispose();
                    return ValueTask.CompletedTask;
                }));
        }

        public Task<S3ObjectInfo?> HeadAsync(
            string objectKey,
            string? versionId = null,
            CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                var found = FindVersionLocked(objectKey, versionId);
                return Task.FromResult(found is null
                    ? null
                    : new S3ObjectInfo(
                        objectKey,
                        found.Bytes.Length,
                        found.ETag,
                        "application/dicom",
                        found.VersionId,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)));
            }
        }

        public Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                return Task.FromResult(_versions.TryGetValue(objectKey, out var versions) && versions.Count > 0);
            }
        }

        public byte[] LatestBytes(string key)
        {
            lock (_gate)
            {
                return _versions[key][^1].Bytes.ToArray();
            }
        }

        public string? LatestETag(string key)
        {
            lock (_gate)
            {
                return _versions[key][^1].ETag;
            }
        }

        public Task<S3MultipartUpload> InitiateMultipartUploadAsync(S3MultipartInitiateRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3UploadedPart> UploadPartAsync(S3UploadPartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<S3PutResult> CompleteMultipartUploadAsync(S3CompleteMultipartRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task AbortMultipartUploadAsync(string objectKey, string uploadId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<S3PutResult> PutMultipartAsync(S3MultipartPutRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private async Task<S3PutResult> PutCoreAsync(S3PutRequest request, CancellationToken cancellationToken)
        {
            byte[] bytes;
            using (var buffer = new MemoryStream())
            {
                await request.Content.CopyToAsync(buffer, cancellationToken);
                bytes = buffer.ToArray();
            }

            lock (_gate)
            {
                if (!_versions.TryGetValue(request.ObjectKey, out var versions))
                {
                    versions = [];
                    _versions[request.ObjectKey] = versions;
                }

                var exists = versions.Count > 0;
                if (request.Conditions?.IfNoneMatch == S3WriteConditions.AnyETag && exists)
                {
                    throw Conflict();
                }

                if (request.Conditions?.IfMatch is not null
                    && (!exists || !string.Equals(versions[^1].ETag, request.Conditions.IfMatch, StringComparison.Ordinal)))
                {
                    throw Conflict();
                }

                var etag = $"etag-{++_etagCounter:x8}";
                string? versionId = versioned ? $"v-{++_versionCounter}" : null;
                versions.Add(new StoredVersion(bytes, etag, versionId));
                _committedWrites++;
                return new S3PutResult(request.ObjectKey, bytes.Length, etag, versionId);
            }
        }

        private static S3ProviderException Conflict() =>
            new("PutObject", S3ErrorCategory.Conflict, false, 1, 412, "PreconditionFailed");

        private StoredVersion? FindVersionLocked(string key, string? versionId)
        {
            if (!_versions.TryGetValue(key, out var versions) || versions.Count == 0)
            {
                return null;
            }

            return versionId is null
                ? versions[^1]
                : versions.LastOrDefault(item => string.Equals(item.VersionId, versionId, StringComparison.Ordinal));
        }

        private sealed record StoredVersion(byte[] Bytes, string ETag, string? VersionId);
    }
}
