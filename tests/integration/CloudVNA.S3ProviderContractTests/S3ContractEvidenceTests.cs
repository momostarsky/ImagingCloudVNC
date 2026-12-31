using CloudVNA.Infrastructure.S3;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.S3ProviderContractTests;

/// <summary>CVNA-M1-T02-S04：TC-STO-007 多尺寸流式 Put/Get/Head/Exists 契约证据（本地 MinIO 等价环境）。</summary>
[Collection(S3ContractTestCollection.Name)]
[Trait("Requirement", "CVNA-M1-T02-S04")]
public sealed class S3ContractEvidenceTests(S3ContractFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly AmazonS3ProviderFactory _factory = new();

    [Fact]
    public async Task TcSto007_multisize_streaming_put_get_head_exists_contract()
    {
        await using var provider = CreateProvider(CreateProfile("hospital-a/tc-sto-007/"));
        int[] sizes = [1024, 64 * 1024, 4 * 1024 * 1024, 32 * 1024 * 1024];
        foreach (var size in sizes)
        {
            var key = $"studies/2026/tc-sto-007/size-{size}.bin";
            var seed = 0x7007_0000ul + (ulong)size;
            var metadata = new Dictionary<string, string>
            {
                ["size-bytes"] = size.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["tc"] = "TC-STO-007",
            };
            string expectedHash;
            using (var source = new HashingReadStream(new DeterministicContentStream(size, seed)))
            {
                var put = await provider.PutAsync(new S3PutRequest(
                    key,
                    source,
                    size,
                    "application/octet-stream",
                    metadata));
                Assert.Equal(size, put.ContentLength);
                Assert.False(string.IsNullOrWhiteSpace(put.ETag));
                Assert.DoesNotContain("\"", put.ETag, StringComparison.Ordinal);
                Assert.Equal(size, source.BytesRead);
                expectedHash = source.GetDigestHex();
            }

            var head = await provider.HeadAsync(key);
            Assert.NotNull(head);
            Assert.Equal(size, head!.ContentLength);
            Assert.Equal("application/octet-stream", head.ContentType);
            Assert.Equal(size.ToString(System.Globalization.CultureInfo.InvariantCulture), head.Metadata["size-bytes"]);
            Assert.True(await provider.ExistsAsync(key));

            var content = await provider.GetAsync(key);
            Assert.NotNull(content);
            await using (content!)
            {
                Assert.Equal(size, content.Info.ContentLength);
                var (actualHash, actualLength) = await StreamingEvidence.HashAndCountAsync(content.Content);
                Assert.Equal(size, actualLength);
                Assert.Equal(expectedHash, actualHash);
            }
        }

        const string missingKey = "studies/2026/tc-sto-007/missing.bin";
        Assert.False(await provider.ExistsAsync(missingKey));
        Assert.Null(await provider.HeadAsync(missingKey));
        Assert.Null(await provider.GetAsync(missingKey));
        output.WriteLine(
            $"TC_STO_007=PASS sizes={string.Join(",", sizes)} head_lengths_match=true sha256_all_match=true " +
            "exists_true=true missing_exists=false missing_head=null missing_get=null missing_no_500=true source_seekable=false");
    }

    private IS3Provider CreateProvider(StorageProfile profile) =>
        _factory.Create(profile, new S3ProviderCredentials(fixture.AccessKey, fixture.SecretKey));

    private StorageProfile CreateProfile(string keyPrefix) =>
        StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "tc-sto-007-contract-profile",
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
