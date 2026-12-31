using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T03-S02：ObjectKeyBuilder 前缀强校验与越界守卫（TC-STO-002/TC-STO-003）。</summary>
[Trait("Requirement", "CVNA-M1-T03-S02")]
public sealed class ObjectKeyGuardTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-11111111111a");
    private static readonly Guid TenantB = Guid.Parse("33333333-3333-3333-3333-33333333333c");
    private static readonly Guid ObjectId = Guid.Parse("22222222-2222-2222-2222-22222222222b");
    private const string Prefix = "hospital-a/prod/";

    [Theory]
    [InlineData(null)]
    [InlineData("../evil/")]
    [InlineData("a/../../b/")]
    [InlineData("/leading/")]
    [InlineData("a\\b/")]
    [InlineData("a/\u0001b/")]
    [InlineData("a//b/")]
    [InlineData("   ")]
    [InlineData("bad space/")]
    [InlineData("missing-trailing")]
    [InlineData("%2e%2e/")]
    [InlineData("a/\u00e9/")]
    [InlineData(".hidden/")]
    [InlineData("_leading/")]
    [InlineData("-leading/")]
    public void Profile_prefix_invalid_values_are_rejected_with_configuration_error_code(string? invalidPrefix)
    {
        var exception = Assert.Throws<ObjectKeyGuardException>(
            () => new ObjectKeyBuilder(TenantA, invalidPrefix));

        Assert.Equal(ObjectKeyErrorCodes.PrefixInvalid, exception.ErrorCode);
        Assert.Equal("profileKeyPrefix", exception.ParamName);
        Assert.IsType<ArgumentException>(exception.InnerException);
    }

    [Fact]
    public void Profile_prefix_overlong_and_boundary_values_follow_prd_rule()
    {
        var maxValid = new string('a', 127) + "/";
        var overlong = new string('a', 128) + "/";

        var builder = new ObjectKeyBuilder(TenantA, maxValid);
        Assert.Equal(maxValid, builder.ProfileKeyPrefix);
        Assert.Equal(ObjectKeyRules.Build(TenantA, ObjectId, maxValid), builder.Build(ObjectId));

        var exception = Assert.Throws<ObjectKeyGuardException>(() => new ObjectKeyBuilder(TenantA, overlong));
        Assert.Equal(ObjectKeyErrorCodes.PrefixInvalid, exception.ErrorCode);

        var hugeException = Assert.Throws<ObjectKeyGuardException>(
            () => new ObjectKeyBuilder(TenantA, new string('a', 300) + "/"));
        Assert.Equal(ObjectKeyErrorCodes.PrefixInvalid, hugeException.ErrorCode);
    }

    [Fact]
    public void Empty_prefix_is_legal_under_prd_7_2_and_multilevel_prefix_is_preserved()
    {
        var emptyPrefixBuilder = new ObjectKeyBuilder(TenantA, "");
        var expectedEmpty = $"tenants/{TenantA:D}/objects/{ObjectId:D}";
        Assert.Equal("", emptyPrefixBuilder.ProfileKeyPrefix);
        Assert.Equal(expectedEmpty, emptyPrefixBuilder.Build(ObjectId));
        Assert.Equal(expectedEmpty, emptyPrefixBuilder.EnsureWithinProfile(expectedEmpty));

        const string multiLevel = "hospitals/h1/";
        var profilePrefixBuilder = new ObjectKeyBuilder(TenantA, multiLevel);
        var key = profilePrefixBuilder.Build(ObjectId);
        Assert.Equal("hospitals/h1/", profilePrefixBuilder.ProfileKeyPrefix);
        Assert.Equal($"hospitals/h1/tenants/{TenantA:D}/objects/{ObjectId:D}", key);
        Assert.DoesNotContain("..", key, StringComparison.Ordinal);
        Assert.DoesNotContain("//", key, StringComparison.Ordinal);
        Assert.Equal(key, profilePrefixBuilder.EnsureWithinProfile(key));
    }

    [Fact]
    public void EnsureWithinProfile_rejects_other_tenant_and_other_profile_keys_with_clear_codes()
    {
        var tenantABuilder = new ObjectKeyBuilder(TenantA, Prefix);
        var tenantBBuilder = new ObjectKeyBuilder(TenantB, Prefix);

        var crossTenantException = Assert.Throws<ObjectKeyGuardException>(
            () => tenantABuilder.EnsureWithinProfile(tenantBBuilder.Build(ObjectId)));
        Assert.Equal(ObjectKeyErrorCodes.TenantMismatch, crossTenantException.ErrorCode);
        Assert.Equal("objectKey", crossTenantException.ParamName);

        var otherPrefixKey = ObjectKeyRules.Build(TenantA, ObjectId, "hospital-b/prod/");
        var outOfProfile = Assert.Throws<ObjectKeyGuardException>(
            () => tenantABuilder.EnsureWithinProfile(otherPrefixKey));
        Assert.Equal(ObjectKeyErrorCodes.OutOfProfile, outOfProfile.ErrorCode);

        var prefixSpoof = ObjectKeyRules.Build(TenantA, ObjectId, "hospital-a/prod2/");
        Assert.Equal(
            ObjectKeyErrorCodes.OutOfProfile,
            Assert.Throws<ObjectKeyGuardException>(() => tenantABuilder.EnsureWithinProfile(prefixSpoof)).ErrorCode);

        var expectedWithPrefix = tenantABuilder.Build(ObjectId);
        var unprefixedKey = ObjectKeyRules.Build(TenantA, ObjectId, "");
        Assert.Equal(
            ObjectKeyErrorCodes.OutOfProfile,
            Assert.Throws<ObjectKeyGuardException>(() => tenantABuilder.EnsureWithinProfile(unprefixedKey)).ErrorCode);

        var emptyPrefixBuilder = new ObjectKeyBuilder(TenantA, "");
        Assert.Equal(
            ObjectKeyErrorCodes.OutOfProfile,
            Assert.Throws<ObjectKeyGuardException>(() => emptyPrefixBuilder.EnsureWithinProfile(expectedWithPrefix)).ErrorCode);
    }

    [Fact]
    public void EnsureWithinProfile_rejects_forged_traversal_and_noncanonical_keys()
    {
        var builder = new ObjectKeyBuilder(TenantA, Prefix);
        var valid = builder.Build(ObjectId);
        string?[] forged =
        [
            null,
            "",
            $"../{valid}",
            $"/{valid}",
            valid.Replace("/", "//"),
            valid.Replace("/", "\\"),
            $"hospital-a/prod/../hospital-b/prod/tenants/{TenantA:D}/objects/{ObjectId:D}",
            $"{Prefix}tenants/{TenantA:D}/objects/{ObjectId:D}/extra",
            $"{Prefix}tenants/{TenantA:D}/objects/{ObjectId:D}/",
            $"{Prefix}tenants/{TenantA.ToString("D").ToUpperInvariant()}/objects/{ObjectId:D}",
            $"{Prefix}tenants/{TenantA:N}/objects/{ObjectId:D}",
            $"{Prefix}tenants/{TenantA:D}/objects/{ObjectId.ToString("D").ToUpperInvariant()}",
            $"{Prefix}tenants/{TenantA:D}/objects/{ObjectId:N}",
            $"{Prefix}tenants/{TenantA:D}/objects/00000000-0000-0000-0000-000000000000",
            $"{Prefix} tenants/{TenantA:D}/objects/{ObjectId:D}",
            $"{Prefix}tenants/{TenantA:D}/objects/{ObjectId:D}\u0001",
            $"{Prefix}tenants/{TenantA:D}/objects/{ObjectId:D}/\u00e9",
            $"{Prefix}tenants/{TenantA:D}/objects/{ObjectId:D}/%2e%2e",
            Prefix + new string('a', 260) + $"/tenants/{TenantA:D}/objects/{ObjectId:D}",
        ];

        foreach (var candidate in forged)
        {
            var exception = Assert.Throws<ObjectKeyGuardException>(() => builder.EnsureWithinProfile(candidate));
            Assert.Equal(ObjectKeyErrorCodes.InvalidFormat, exception.ErrorCode);
            Assert.Equal("objectKey", exception.ParamName);
        }

        Assert.Equal(valid, builder.EnsureWithinProfile(valid));
    }

    [Fact]
    public void Builder_property_loop_only_accepts_own_canonical_keys_and_rejects_mutations()
    {
        var random = new Random(404);
        string[] prefixes = ["", "a/", "hospital-a/prod/", "tenant_01/region-1/"];
        var accepted = 0;
        for (var i = 0; i < 200; i++)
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
            var builder = new ObjectKeyBuilder(tenantId, prefix);
            var key = builder.Build(objectId);
            Assert.Equal(key, builder.EnsureWithinProfile(key));
            accepted++;

            var otherTenant = new Guid(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, (byte)(i % 255 + 1) });
            var otherKey = ObjectKeyRules.Build(otherTenant, objectId, prefix);
            Assert.NotEqual(key, otherKey);
            Assert.Equal(
                ObjectKeyErrorCodes.TenantMismatch,
                Assert.Throws<ObjectKeyGuardException>(() => builder.EnsureWithinProfile(otherKey)).ErrorCode);

            string[] mutations =
            [
                key.Replace("/", "//"),
                key + "/..",
                "/" + key,
                key.Replace("/", "\\"),
                key + "/extra",
                key.Replace(objectId.ToString("D"), objectId.ToString("D").ToUpperInvariant()),
            ];
            foreach (var mutation in mutations)
            {
                Assert.Throws<ObjectKeyGuardException>(() => builder.EnsureWithinProfile(mutation));
            }
        }

        Assert.InRange(accepted, 190, 200);
    }
}
