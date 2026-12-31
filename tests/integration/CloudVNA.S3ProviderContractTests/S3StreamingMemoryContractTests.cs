using System.Diagnostics;
using System.Globalization;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>CVNA-M1-T02-S04：TC-STO-017 1 GiB 流式 Put/Get 单实例 RSS 预算（单并发与 10 并发，固定 cgroup 内存限额）。</summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T02-S04")]
public sealed class S3StreamingMemoryContractTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const long WarmupBytes = 16L * 1024 * 1024;
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task TcSto017_single_concurrency_1gib_streaming_rss_within_budget()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/memory-single/"));
        await WarmupAsync(provider, "memory/warmup-single.bin");

        await using var sampler = new RssSampler("single_1gib");
        const string key = "memory/single/tc-sto-017-1gib.bin";
        const ulong seed = 0x0170_0001_0000_0001ul;
        const int expectedParts = (int)((StreamingEvidence.OneGiB + S3MultipartConstraints.DefaultPartSizeBytes - 1)
            / S3MultipartConstraints.DefaultPartSizeBytes);

        sampler.SetPhase("upload");
        var uploadWatch = Stopwatch.StartNew();
        S3PutResult put;
        string expectedHash;
        using (var source = new HashingReadStream(new DeterministicContentStream(StreamingEvidence.OneGiB, seed)))
        {
            put = await provider.PutMultipartAsync(new S3MultipartPutRequest(key, source));
            Assert.Equal(StreamingEvidence.OneGiB, source.BytesRead);
            expectedHash = source.GetDigestHex();
        }

        uploadWatch.Stop();
        Assert.Equal(StreamingEvidence.OneGiB, put.ContentLength);
        Assert.EndsWith($"-{expectedParts}", put.ETag, StringComparison.Ordinal);

        sampler.SetPhase("download");
        var downloadWatch = Stopwatch.StartNew();
        var content = await provider.GetAsync(key);
        Assert.NotNull(content);
        string actualHash;
        long actualLength;
        await using (content!)
        {
            Assert.Equal(StreamingEvidence.OneGiB, content.Info.ContentLength);
            (actualHash, actualLength) = await StreamingEvidence.HashAndCountAsync(content.Content);
        }

        downloadWatch.Stop();
        var summary = sampler.StopAndFlush();
        Assert.Equal(StreamingEvidence.OneGiB, actualLength);
        Assert.Equal(expectedHash, actualHash);
        AssertMemoryBudget(summary);

        output.WriteLine(
            $"TC_STO_017_SINGLE=PASS object_size_bytes={StreamingEvidence.OneGiB} parts={expectedParts} " +
            $"upload_ms={uploadWatch.ElapsedMilliseconds} download_ms={downloadWatch.ElapsedMilliseconds} " +
            $"sha256_match=true rss_baseline_mib={StreamingEvidence.Mib(summary.BaselineRssBytes)} " +
            $"rss_peak_mib={StreamingEvidence.Mib(summary.PeakRssBytes)} " +
            $"rss_delta_mib={StreamingEvidence.Mib(summary.DeltaRssBytes)} " +
            $"threshold_mib=256.00 cgroup_limit_mib={StreamingEvidence.Mib(summary.MemoryLimitBytes)} " +
            $"cgroup_peak_mib={StreamingEvidence.Mib(summary.PeakCgroupBytes)} oom=false");
    }

    [Fact]
    public async Task TcSto017_ten_concurrent_1gib_streaming_rss_within_budget()
    {
        const int workers = 10;
        var providers = Enumerable.Range(0, workers)
            .Select(_ => CreateProvider(CreateProfile("hospital-a/memory-concurrent/")))
            .ToArray();
        try
        {
            await Task.WhenAll(providers.Select((provider, index) =>
                WarmupAsync(provider, $"memory/warmup-concurrent-{index}.bin")));

            await using var sampler = new RssSampler("concurrent_10x1gib");
            var runId = Guid.NewGuid().ToString("N");
            var keys = Enumerable.Range(0, workers)
                .Select(index => $"memory/concurrent/{runId}/worker-{index}.bin")
                .ToArray();
            var seeds = Enumerable.Range(0, workers)
                .Select(index => 0x0170_1000_0000_0001ul + (ulong)index)
                .ToArray();
            const int expectedParts = 128;

            sampler.SetPhase("upload");
            var uploadWatch = Stopwatch.StartNew();
            var uploaded = await Task.WhenAll(Enumerable.Range(0, workers).Select(index => Task.Run(() =>
                UploadOneAsync(providers[index], keys[index], seeds[index], StreamingEvidence.OneGiB, expectedParts))));
            uploadWatch.Stop();

            sampler.SetPhase("download");
            var downloadWatch = Stopwatch.StartNew();
            var downloaded = await Task.WhenAll(Enumerable.Range(0, workers).Select(index => Task.Run(() =>
                DownloadAndHashAsync(providers[index], keys[index], StreamingEvidence.OneGiB, expectedParts))));
            downloadWatch.Stop();
            var summary = sampler.StopAndFlush();

            var shaMatches = 0;
            for (var i = 0; i < workers; i++)
            {
                Assert.Equal(StreamingEvidence.OneGiB, uploaded[i].Put.ContentLength);
                Assert.EndsWith($"-{expectedParts}", uploaded[i].Put.ETag, StringComparison.Ordinal);
                Assert.Equal(StreamingEvidence.OneGiB, downloaded[i].Length);
                Assert.Equal(uploaded[i].ExpectedHash, downloaded[i].ActualHash);
                shaMatches++;
            }

            AssertMemoryBudget(summary);
            output.WriteLine(
                $"TC_STO_017_CONCURRENCY_10=PASS workers={workers} object_size_bytes={StreamingEvidence.OneGiB} " +
                $"total_bytes={StreamingEvidence.OneGiB * workers} parts_per_object={expectedParts} " +
                $"upload_ms={uploadWatch.ElapsedMilliseconds} download_ms={downloadWatch.ElapsedMilliseconds} " +
                $"sha256_match_count={shaMatches}/{workers} " +
                $"rss_baseline_mib={StreamingEvidence.Mib(summary.BaselineRssBytes)} " +
                $"rss_peak_mib={StreamingEvidence.Mib(summary.PeakRssBytes)} " +
                $"rss_delta_mib={StreamingEvidence.Mib(summary.DeltaRssBytes)} " +
                $"threshold_mib=256.00 cgroup_limit_mib={StreamingEvidence.Mib(summary.MemoryLimitBytes)} " +
                $"cgroup_peak_mib={StreamingEvidence.Mib(summary.PeakCgroupBytes)} oom=false");
        }
        finally
        {
            foreach (var provider in providers)
            {
                await provider.DisposeAsync();
            }
        }
    }

    private static async Task<(string ExpectedHash, S3PutResult Put)> UploadOneAsync(
        IS3Provider provider,
        string key,
        ulong seed,
        long size,
        int expectedParts)
    {
        using var source = new HashingReadStream(new DeterministicContentStream(size, seed));
        var put = await provider.PutMultipartAsync(new S3MultipartPutRequest(key, source));
        if (source.BytesRead != size)
        {
            throw new InvalidOperationException($"Upload read {source.BytesRead} bytes instead of {size}.");
        }

        var etag = put.ETag ?? throw new InvalidOperationException("Multipart upload returned null ETag.");
        if (!etag.EndsWith($"-{expectedParts}", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Unexpected multipart ETag '{etag}'.");
        }

        return (source.GetDigestHex(), put);
    }

    private static async Task<(string ActualHash, long Length)> DownloadAndHashAsync(
        IS3Provider provider,
        string key,
        long size,
        int expectedParts)
    {
        var content = await provider.GetAsync(key)
            ?? throw new InvalidOperationException($"Downloaded object '{key}' was missing.");
        try
        {
            if (content.Info.ContentLength != size)
            {
                throw new InvalidOperationException(
                    $"Downloaded ContentLength {content.Info.ContentLength} instead of {size}.");
            }

            var etag = content.Info.ETag ?? throw new InvalidOperationException("Downloaded object returned null ETag.");
            if (!etag.EndsWith($"-{expectedParts}", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Unexpected downloaded ETag '{etag}'.");
            }

            return await StreamingEvidence.HashAndCountAsync(content.Content);
        }
        finally
        {
            await content.DisposeAsync();
        }
    }

    private async Task WarmupAsync(IS3Provider provider, string key)
    {
        using (var source = new DeterministicContentStream(WarmupBytes, 0x0170_FFFF_0000_0001ul))
        {
            await provider.PutMultipartAsync(new S3MultipartPutRequest(key, source));
        }

        var content = await provider.GetAsync(key);
        Assert.NotNull(content);
        await using (content!)
        {
            var (_, length) = await StreamingEvidence.HashAndCountAsync(content.Content);
            Assert.Equal(WarmupBytes, length);
        }
    }

    private static void AssertMemoryBudget(RssSummary summary)
    {
        Assert.True(
            summary.MemoryLimitBytes > 0,
            "TC-STO-017 必须在固定 cgroup 内存限额下运行，但未检测到有限的 memory.max。");
        Assert.True(
            summary.PeakCgroupBytes > 0 && summary.PeakCgroupBytes <= summary.MemoryLimitBytes,
            "cgroup memory.current 峰值缺失或超过固定限额。");
        Assert.True(
            summary.DeltaRssBytes < StreamingEvidence.RssThresholdBytes,
            string.Create(
                CultureInfo.InvariantCulture,
                $"RSS 增量 {StreamingEvidence.Mib(summary.DeltaRssBytes)} MiB 超过 256 MiB 预算。"));
    }

    private IS3Provider CreateProvider(StorageProfile profile) =>
        _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));

    private StorageProfile CreateProfile(string keyPrefix) =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "tc-sto-017-memory-profile",
            StorageProviderType.S3,
            fixture.Endpoint,
            fixture.Region,
            fixture.Bucket,
            keyPrefix,
            "env://CLOUDVNA_S3_TEST_SECRET_REF",
            StorageEncryptionMode.EnvelopeAesGcm,
            "local-kek://contract-test",
            true,
            true,
            true,
            StorageLifecycleClass.Standard);
}
