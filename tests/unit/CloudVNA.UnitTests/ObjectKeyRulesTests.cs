using System.Text;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T03-S01：Canonical ObjectKey 规范化纯函数与等价输入属性测试。</summary>
[Trait("Requirement", "CVNA-M1-T03-S01")]
public sealed class ObjectKeyRulesTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ObjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Theory]
    [InlineData("", "")]
    [InlineData("a/", "a/")]
    [InlineData("hospital-a/prod/", "hospital-a/prod/")]
    [InlineData("tenant_01/region-1/", "tenant_01/region-1/")]
    [InlineData("A9/", "A9/")]
    public void Prefix_empty_or_valid_relative_prefix_is_preserved_idempotently(string input, string expected)
    {
        var normalized = ObjectKeyRules.NormalizeProfileKeyPrefix(input);

        Assert.Equal(expected, normalized);
        Assert.Equal(normalized, ObjectKeyRules.NormalizeProfileKeyPrefix(normalized));
        Assert.Same(normalized, ObjectKeyRules.NormalizeProfileKeyPrefix(normalized));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/leading/")]
    [InlineData("missing-trailing")]
    [InlineData("a//b/")]
    [InlineData("a/../b/")]
    [InlineData("a/..")]
    [InlineData("../evil/")]
    [InlineData("bad space/")]
    [InlineData("bad\tspace/")]
    [InlineData(" leading/")]
    [InlineData("trailing /")]
    [InlineData("back\\slash/")]
    [InlineData("_leading/")]
    [InlineData("-leading/")]
    [InlineData(".hidden/")]
    [InlineData("a/%2e%2e/")]
    [InlineData("a/b\u0001/")]
    [InlineData("a/é/")]
    public void Prefix_rejects_ambiguous_or_invalid_values(string? input)
    {
        var exception = Assert.Throws<ArgumentException>(() => ObjectKeyRules.NormalizeProfileKeyPrefix(input));

        Assert.Equal("keyPrefix", exception.ParamName);
    }

    [Fact]
    public void Prefix_length_boundary_is_128_characters_and_overlong_is_rejected()
    {
        var maxValid = new string('a', 127) + "/";
        var overlong = new string('a', 128) + "/";

        Assert.Equal(128, maxValid.Length);
        Assert.Equal(maxValid, ObjectKeyRules.NormalizeProfileKeyPrefix(maxValid));
        Assert.Throws<ArgumentException>(() => ObjectKeyRules.NormalizeProfileKeyPrefix(overlong));
        Assert.Throws<ArgumentException>(() => ObjectKeyRules.NormalizeProfileKeyPrefix(new string('a', 257) + "/"));
    }

    [Fact]
    public void Identifier_normalizes_equivalent_uuid_forms_to_lowercase_d()
    {
        var expected = "11111111-1111-1111-1111-111111111111";
        string[] equivalents =
        [
            TenantId.ToString("D"),
            TenantId.ToString("D").ToUpperInvariant(),
            TenantId.ToString("N"),
            TenantId.ToString("N").ToUpperInvariant(),
            TenantId.ToString("B"),
            TenantId.ToString("B").ToUpperInvariant(),
            TenantId.ToString("P"),
        ];

        foreach (var variant in equivalents)
        {
            Assert.Equal(expected, ObjectKeyRules.NormalizeIdentifier(variant, "tenantId"));
            Assert.Equal(TenantId, ObjectKeyRules.ParseIdentifier(variant, "tenantId"));
        }

        var random = new Random(20261231);
        var buffer = new byte[16];
        for (var i = 0; i < 200; i++)
        {
            random.NextBytes(buffer);
            var guid = new Guid(buffer);
            if (guid == Guid.Empty)
            {
                continue;
            }

            var canonical = guid.ToString("D");
            Assert.Equal(canonical, ObjectKeyRules.NormalizeIdentifier(guid.ToString("D"), "id"));
            Assert.Equal(canonical, ObjectKeyRules.NormalizeIdentifier(guid.ToString("D").ToUpperInvariant(), "id"));
            Assert.Equal(canonical, ObjectKeyRules.NormalizeIdentifier(guid.ToString("N"), "id"));
            Assert.Equal(canonical, ObjectKeyRules.NormalizeIdentifier(guid.ToString("B"), "id"));
            Assert.Equal(canonical, ObjectKeyRules.NormalizeIdentifier(guid.ToString("P"), "id"));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-uuid")]
    [InlineData("11111111-1111-1111-1111-11111111111")]
    [InlineData(" 11111111-1111-1111-1111-111111111111")]
    [InlineData("{11111111-1111-1111-1111-111111111111")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void Identifier_rejects_empty_or_malformed_values(string? input)
    {
        var exception = Assert.Throws<ArgumentException>(() => ObjectKeyRules.NormalizeIdentifier(input, "tenantId"));

        Assert.Equal("tenantId", exception.ParamName);
    }

    [Fact]
    public void Build_matches_prd_formula_and_equivalent_inputs_produce_identical_key()
    {
        const string prefix = "hospital-a/prod/";
        var expected = $"{prefix}tenants/{TenantId:D}/objects/{ObjectId:D}";
        var expectedWithoutPrefix = $"tenants/{TenantId:D}/objects/{ObjectId:D}";

        Assert.Equal(expected, ObjectKeyRules.Build(TenantId, ObjectId, prefix));
        Assert.Equal(expectedWithoutPrefix, ObjectKeyRules.Build(TenantId, ObjectId));
        Assert.Equal(expectedWithoutPrefix, ObjectKeyRules.Build(TenantId, ObjectId, ""));
        Assert.Equal(expected, ObjectKeyRules.Build(
            TenantId.ToString("D").ToUpperInvariant(),
            ObjectId.ToString("N").ToUpperInvariant(),
            prefix));
        Assert.Equal(
            ObjectKeyRules.Build(TenantId, ObjectId, prefix),
            ObjectKeyRules.Build(
                ObjectKeyRules.NormalizeIdentifier(TenantId.ToString("B"), "tenantId"),
                ObjectKeyRules.NormalizeIdentifier(ObjectId.ToString("P"), "objectId"),
                ObjectKeyRules.NormalizeProfileKeyPrefix(prefix)));
    }

    [Fact]
    public void Build_property_loop_generates_canonical_phi_free_keys_within_byte_budget()
    {
        var random = new Random(303);
        string[] prefixes = ["", "a/", "hospital-a/", "tenant_01/region-1/", "H/"];
        for (var i = 0; i < 250; i++)
        {
            var tenantBytes = new byte[16];
            var objectBytes = new byte[16];
            random.NextBytes(tenantBytes);
            random.NextBytes(objectBytes);
            var tenantId = new Guid(tenantBytes);
            var objectId = new Guid(objectBytes);
            if (tenantId == Guid.Empty || objectId == Guid.Empty)
            {
                continue;
            }

            var prefix = prefixes[i % prefixes.Length];
            var key = ObjectKeyRules.Build(tenantId, objectId, prefix);

            Assert.Equal($"{prefix}tenants/{tenantId:D}/objects/{objectId:D}", key);
            Assert.DoesNotContain("..", key, StringComparison.Ordinal);
            Assert.DoesNotContain("//", key, StringComparison.Ordinal);
            Assert.DoesNotContain('\\', key);
            Assert.DoesNotContain("patient", key, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("name", key, StringComparison.OrdinalIgnoreCase);
            Assert.True(Encoding.UTF8.GetByteCount(key) <= ObjectKeyRules.MaxObjectKeyBytes);
            Assert.InRange(Encoding.UTF8.GetByteCount(key), 88, 256);
            Assert.Equal(key, ObjectKeyRules.Build(tenantId.ToString("N").ToUpperInvariant(), objectId.ToString("P").ToLowerInvariant(), prefix));
        }

        var maxPrefix = new string('b', 127) + "/";
        var maxKey = ObjectKeyRules.Build(TenantId, ObjectId, maxPrefix);
        Assert.Equal(128 + 8 + 36 + 9 + 36, Encoding.UTF8.GetByteCount(maxKey));
        Assert.True(Encoding.UTF8.GetByteCount(maxKey) <= ObjectKeyRules.MaxObjectKeyBytes);
    }

    [Fact]
    public void Build_rejects_empty_ids_and_invalid_prefix_with_parameter_names()
    {
        Assert.Equal("tenantId", Assert.Throws<ArgumentException>(() => ObjectKeyRules.Build(Guid.Empty, ObjectId)).ParamName);
        Assert.Equal("objectId", Assert.Throws<ArgumentException>(() => ObjectKeyRules.Build(TenantId, Guid.Empty)).ParamName);
        Assert.Equal("keyPrefix", Assert.Throws<ArgumentException>(() => ObjectKeyRules.Build(TenantId, ObjectId, "../evil/")).ParamName);
        Assert.Equal("tenantId", Assert.Throws<ArgumentException>(() => ObjectKeyRules.Build("bad", ObjectId.ToString("D"))).ParamName);
        Assert.Equal("objectId", Assert.Throws<ArgumentException>(() => ObjectKeyRules.Build(TenantId.ToString("D"), "bad")).ParamName);
    }

    [Fact]
    public void StorageProfile_uses_shared_canonical_prefix_validation()
    {
        var profile = StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "primary",
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            "cvna-e1-primary",
            "hospital-a/prod/",
            "vault://kv/cvna/s3",
            StorageEncryptionMode.SseKms,
            "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
            true,
            true,
            true,
            StorageLifecycleClass.Standard);

        Assert.Equal(ObjectKeyRules.NormalizeProfileKeyPrefix("hospital-a/prod/"), profile.KeyPrefix);
        Assert.Throws<ArgumentException>(() => StorageProfile.Create(
            TenantId,
            Guid.NewGuid(),
            "primary",
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            "cvna-e1-primary",
            "a/../b/",
            "vault://kv/cvna/s3",
            StorageEncryptionMode.SseKms,
            "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555",
            true,
            true,
            true,
            StorageLifecycleClass.Standard));
    }
}
