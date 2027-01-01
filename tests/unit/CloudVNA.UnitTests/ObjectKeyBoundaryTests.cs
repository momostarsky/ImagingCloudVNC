using System.Reflection;
using System.Text;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T03-S03：ObjectKey 边界、跨租户/跨 Profile 交叉矩阵与外部覆盖入口缺失证明。</summary>
[Trait("Requirement", "CVNA-M1-T03-S03")]
public sealed class ObjectKeyBoundaryTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-11111111111a");
    private static readonly Guid TenantB = Guid.Parse("33333333-3333-3333-3333-33333333333c");
    private static readonly Guid TenantC = Guid.Parse("44444444-4444-4444-4444-44444444444d");
    private static readonly Guid TenantD = Guid.Parse("55555555-5555-5555-5555-55555555555e");
    private static readonly Guid ObjectIdA = Guid.Parse("22222222-2222-2222-2222-22222222222b");
    private static readonly Guid ObjectIdB = Guid.Parse("66666666-6666-6666-6666-66666666666f");
    private static readonly Guid ObjectIdC = Guid.Parse("77777777-7777-7777-7777-777777777770");

    [Fact]
    public void Key_byte_length_boundary_accepts_only_canonical_keys_within_ownership_and_budget()
    {
        Assert.Equal(256, ObjectKeyRules.MaxObjectKeyBytes);

        var minBuilder = new ObjectKeyBuilder(TenantA, "");
        var minKey = minBuilder.Build(ObjectIdA);
        Assert.Equal(89, Encoding.UTF8.GetByteCount(minKey));
        Assert.Equal(minKey, minBuilder.EnsureWithinProfile(minKey));

        var maxPrefix = new string('a', 127) + "/";
        Assert.Equal(128, maxPrefix.Length);
        var maxBuilder = new ObjectKeyBuilder(TenantA, maxPrefix);
        var maxKey = maxBuilder.Build(ObjectIdA);
        Assert.Equal(217, maxKey.Length);
        Assert.Equal(217, Encoding.UTF8.GetByteCount(maxKey));
        Assert.True(Encoding.UTF8.GetByteCount(maxKey) < ObjectKeyRules.MaxObjectKeyBytes);
        Assert.Equal(maxKey, maxBuilder.EnsureWithinProfile(maxKey));

        var otherPrefix256 = new string('b', 166) + "/";
        var otherKey256 = $"{otherPrefix256}tenants/{TenantA:D}/objects/{ObjectIdA:D}";
        Assert.Equal(256, Encoding.UTF8.GetByteCount(otherKey256));
        Assert.Equal(
            ObjectKeyErrorCodes.OutOfProfile,
            Assert.Throws<ObjectKeyGuardException>(() => maxBuilder.EnsureWithinProfile(otherKey256)).ErrorCode);

        var otherPrefix257 = new string('b', 167) + "/";
        var otherKey257 = $"{otherPrefix257}tenants/{TenantA:D}/objects/{ObjectIdA:D}";
        Assert.Equal(257, Encoding.UTF8.GetByteCount(otherKey257));
        Assert.Equal(
            ObjectKeyErrorCodes.InvalidFormat,
            Assert.Throws<ObjectKeyGuardException>(() => maxBuilder.EnsureWithinProfile(otherKey257)).ErrorCode);

        var overlongTail = maxKey + new string('c', 40);
        Assert.True(Encoding.UTF8.GetByteCount(overlongTail) > ObjectKeyRules.MaxObjectKeyBytes);
        Assert.Equal(
            ObjectKeyErrorCodes.InvalidFormat,
            Assert.Throws<ObjectKeyGuardException>(() => maxBuilder.EnsureWithinProfile(overlongTail)).ErrorCode);
    }

    [Fact]
    public void Prefixes_that_are_prefixes_of_each_other_never_cross_accept()
    {
        string[] prefixes =
        [
            "",
            "a/",
            "a/b/",
            "a/b/c/",
            "a/bc/",
            "ab/",
            "ab/c/",
            "hospital-a/prod/",
            "hospital-a/prod/x/",
            "hospital-a/prod2/",
        ];
        var probes = 0;
        for (var i = 0; i < prefixes.Length; i++)
        {
            var builder = new ObjectKeyBuilder(TenantA, prefixes[i]);
            var own = builder.Build(ObjectIdA);
            Assert.Equal(own, builder.EnsureWithinProfile(own));

            for (var j = 0; j < prefixes.Length; j++)
            {
                if (i == j)
                {
                    continue;
                }

                var foreign = new ObjectKeyBuilder(TenantA, prefixes[j]).Build(ObjectIdA);
                var exception = Assert.Throws<ObjectKeyGuardException>(() => builder.EnsureWithinProfile(foreign));
                Assert.Equal(ObjectKeyErrorCodes.OutOfProfile, exception.ErrorCode);
                probes++;
            }

            var crossTenant = new ObjectKeyBuilder(TenantB, prefixes[i]).Build(ObjectIdA);
            Assert.NotEqual(own, crossTenant);
            Assert.Equal(
                ObjectKeyErrorCodes.TenantMismatch,
                Assert.Throws<ObjectKeyGuardException>(() => builder.EnsureWithinProfile(crossTenant)).ErrorCode);
            probes++;
        }

        Assert.Equal(prefixes.Length * prefixes.Length, probes);
    }

    [Fact]
    public void Cross_tenant_and_cross_profile_matrix_has_zero_unauthorized_accepts()
    {
        Guid[] tenants = [TenantA, TenantB, TenantC, TenantD];
        string[] prefixes = ["", "shared/prod/", "hospital-a/prod/", "tenant_01/region-1/"];
        Guid[] objectIds = [ObjectIdA, ObjectIdB, ObjectIdC];

        var keys = new List<(Guid Tenant, string Prefix, Guid ObjectId, string Key)>();
        foreach (var tenant in tenants)
        {
            foreach (var prefix in prefixes)
            {
                var builder = new ObjectKeyBuilder(tenant, prefix);
                foreach (var objectId in objectIds)
                {
                    keys.Add((tenant, prefix, objectId, builder.Build(objectId)));
                }
            }
        }

        Assert.Equal(48, keys.Count);
        var authorized = 0;
        var rejectedCrossTenant = 0;
        var rejectedCrossProfile = 0;
        foreach (var tenant in tenants)
        {
            foreach (var prefix in prefixes)
            {
                var builder = new ObjectKeyBuilder(tenant, prefix);
                foreach (var candidate in keys)
                {
                    var sameTenant = candidate.Tenant == tenant;
                    var samePrefix = string.Equals(candidate.Prefix, prefix, StringComparison.Ordinal);
                    if (sameTenant && samePrefix)
                    {
                        Assert.Equal(candidate.Key, builder.EnsureWithinProfile(candidate.Key));
                        authorized++;
                        continue;
                    }

                    var exception = Assert.Throws<ObjectKeyGuardException>(() => builder.EnsureWithinProfile(candidate.Key));
                    if (!samePrefix)
                    {
                        Assert.Equal(ObjectKeyErrorCodes.OutOfProfile, exception.ErrorCode);
                        rejectedCrossProfile++;
                    }
                    else
                    {
                        Assert.Equal(ObjectKeyErrorCodes.TenantMismatch, exception.ErrorCode);
                        rejectedCrossTenant++;
                    }
                }
            }
        }

        Assert.Equal(48, authorized);
        Assert.Equal(768, authorized + rejectedCrossTenant + rejectedCrossProfile);
        Assert.Equal(4 * 4 * 3 * 3, rejectedCrossTenant);
        Assert.Equal(768 - authorized - rejectedCrossTenant, rejectedCrossProfile);
    }

    [Fact]
    public void Public_builder_surface_has_no_external_object_key_override_entry()
    {
        var builderType = typeof(ObjectKeyBuilder);
        var constructor = Assert.Single(builderType.GetConstructors());
        var constructorParameters = constructor.GetParameters();
        Assert.Equal(new[] { "tenantId", "profileKeyPrefix" }, constructorParameters.Select(p => p.Name!));
        Assert.Equal(new[] { typeof(Guid), typeof(string) }, constructorParameters.Select(p => p.ParameterType));

        var publicInstance = builderType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var publicStatic = builderType.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.Empty(publicStatic);
        var buildOverloads = publicInstance.Where(m => m.Name == nameof(ObjectKeyBuilder.Build)).ToArray();
        var build = Assert.Single(buildOverloads);
        var buildParameter = Assert.Single(build.GetParameters());
        Assert.Equal(typeof(Guid), buildParameter.ParameterType);
        Assert.Equal(typeof(string), build.ReturnType);

        var ensure = Assert.Single(publicInstance, m => m.Name == nameof(ObjectKeyBuilder.EnsureWithinProfile));
        var ensureParameter = Assert.Single(ensure.GetParameters());
        Assert.Equal(typeof(string), ensureParameter.ParameterType);
        Assert.Equal(typeof(string), ensure.ReturnType);

        var properties = builderType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "ProfileKeyPrefix", "TenantId" }, properties.Select(p => p.Name));
        Assert.All(properties, property => Assert.False(property.CanWrite));

        var forbiddenParameterNames = new[]
        {
            "objectKey", "fullKey", "rawKey", "storageKey", "externalKey", "path", "key",
        };
        foreach (var method in publicInstance.Where(m => m.Name != nameof(ObjectKeyBuilder.EnsureWithinProfile)))
        {
            Assert.DoesNotContain(
                method.GetParameters(),
                parameter => forbiddenParameterNames.Contains(parameter.Name, StringComparer.OrdinalIgnoreCase));
        }

        var rulesType = typeof(ObjectKeyRules);
        var rulesMethods = rulesType.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        foreach (var method in rulesMethods)
        {
            Assert.DoesNotContain(
                method.GetParameters(),
                parameter => forbiddenParameterNames.Contains(parameter.Name, StringComparer.OrdinalIgnoreCase));
        }

        var rulesBuildOverloads = rulesMethods.Where(m => m.Name == nameof(ObjectKeyRules.Build)).ToArray();
        Assert.Equal(2, rulesBuildOverloads.Length);
        Assert.Contains(
            rulesBuildOverloads,
            m => m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(Guid), typeof(Guid), typeof(string) }));
        Assert.Contains(
            rulesBuildOverloads,
            m => m.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(string), typeof(string), typeof(string) }));
        Assert.DoesNotContain(rulesMethods, m => m.Name == "Build" && m.GetParameters().Length == 1);
    }

    [Fact]
    public void Prefix_character_boundaries_and_uuid_extremes_follow_canonical_rules()
    {
        var maxGlobals = new ObjectKeyBuilder(TenantA, "a_1-Z/");
        Assert.Equal("a_1-Z/", maxGlobals.ProfileKeyPrefix);
        var key = maxGlobals.Build(ObjectIdA);
        Assert.StartsWith("a_1-Z/tenants/", key, StringComparison.Ordinal);
        Assert.Equal(key, maxGlobals.EnsureWithinProfile(key));

        var digitPrefixed = new ObjectKeyBuilder(TenantC, "1/2/");
        Assert.Equal("1/2/", digitPrefixed.ProfileKeyPrefix);
        var digitKey = digitPrefixed.Build(ObjectIdB);
        Assert.Equal($"1/2/tenants/{TenantC:D}/objects/{ObjectIdB:D}", digitKey);
        Assert.Equal(digitKey, digitPrefixed.EnsureWithinProfile(digitKey));

        var exoticPrefix = "a" + new string('_', 61) + "-" + new string('9', 64) + "/";
        Assert.Equal(128, exoticPrefix.Length);
        var exoticBuilder = new ObjectKeyBuilder(TenantD, exoticPrefix);
        var exoticKey = exoticBuilder.Build(ObjectIdC);
        Assert.Equal(217, exoticKey.Length);
        Assert.Equal(exoticKey, exoticBuilder.EnsureWithinProfile(exoticKey));

        string[] invalidPrefixes =
        [
            "a.b/",
            "a+b/",
            "a@b/",
            "a:b/",
            "a\u00e9/",
            "a\tb/",
            "a\u0000b/",
            "a b/",
            "a/b/c",
            "a/b//c/",
            new string('a', 128) + "/",
        ];
        foreach (var invalid in invalidPrefixes)
        {
            var exception = Assert.Throws<ObjectKeyGuardException>(() => new ObjectKeyBuilder(TenantA, invalid));
            Assert.Equal(ObjectKeyErrorCodes.PrefixInvalid, exception.ErrorCode);
        }

        var minGuid = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var maxGuid = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        foreach (var tenant in new[] { minGuid, maxGuid })
        {
            foreach (var objectId in new[] { minGuid, maxGuid })
            {
                var builder = new ObjectKeyBuilder(tenant, "edge/");
                var canonical = builder.Build(objectId);
                Assert.Equal($"edge/tenants/{tenant:D}/objects/{objectId:D}", canonical);
                Assert.Equal(canonical, builder.EnsureWithinProfile(canonical));
            }
        }

        var tenantBuilder = new ObjectKeyBuilder(TenantA, "edge/");
        string[] nonCanonicalOrEmpty =
        [
            $"edge/tenants/{TenantA.ToString("D").ToUpperInvariant()}/objects/{ObjectIdA:D}",
            $"edge/tenants/{TenantA:N}/objects/{ObjectIdA:D}",
            $"edge/tenants/{TenantA:B}/objects/{ObjectIdA:D}",
            $"edge/tenants/{TenantA:P}/objects/{ObjectIdA:D}",
            $"edge/tenants/{TenantA:D}/objects/{ObjectIdA.ToString("D").ToUpperInvariant()}",
            $"edge/tenants/{TenantA:D}/objects/{ObjectIdA:N}",
            $"edge/tenants/{TenantA:D}/objects/{Guid.Empty:D}",
            $"edge/tenants/{Guid.Empty:D}/objects/{ObjectIdA:D}",
        ];
        foreach (var candidate in nonCanonicalOrEmpty)
        {
            Assert.Throws<ObjectKeyGuardException>(() => tenantBuilder.EnsureWithinProfile(candidate));
        }

        Assert.Equal(
            ObjectKeyErrorCodes.TenantMismatch,
            Assert.Throws<ObjectKeyGuardException>(
                () => tenantBuilder.EnsureWithinProfile($"edge/tenants/{Guid.Empty:D}/objects/{ObjectIdA:D}")).ErrorCode);
        Assert.Equal(
            ObjectKeyErrorCodes.InvalidFormat,
            Assert.Throws<ObjectKeyGuardException>(
                () => tenantBuilder.EnsureWithinProfile($"edge/tenants/{TenantA:D}/objects/{Guid.Empty:D}")).ErrorCode);
    }

    [Fact]
    public void Pathological_mutations_and_encoding_bypasses_are_all_rejected()
    {
        var random = new Random(503);
        string[] prefixes = ["", "a/", "shared/prod/", "tenant_01/region-1/"];
        var totalMutations = 0;
        var acceptedMutations = new List<string>();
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

            var otherTenantBytes = tenantBytes.Select(b => (byte)(b ^ 0xFF)).ToArray();
            var otherTenant = new Guid(otherTenantBytes);
            if (otherTenant == Guid.Empty)
            {
                otherTenant = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            }

            var prefix = prefixes[i % prefixes.Length];
            var builder = new ObjectKeyBuilder(tenantId, prefix);
            var valid = builder.Build(objectId);
            Assert.Equal(valid, builder.EnsureWithinProfile(valid));

            var tenantSegment = tenantId.ToString("D");
            var objectSegment = objectId.ToString("D");
            var spoofPrefix = prefix.Length == 0 ? "a/" : prefix + "x/";
            string[] mutations =
            [
                "../" + valid,
                "/" + valid,
                valid + "/",
                valid + "/..",
                valid + "/.",
                valid + "/../" + tenantSegment,
                valid + "/extra",
                valid.Replace("/", "//"),
                valid.Replace("/", "\\"),
                valid.Replace("tenants/", "../tenants/", StringComparison.Ordinal),
                valid.Replace("/objects/", "/objects/../objects/"),
                valid.Replace("/objects/", "/objects//"),
                valid.Replace(tenantSegment, tenantSegment.ToUpperInvariant()),
                valid.Replace(tenantSegment, tenantId.ToString("N")),
                valid.Replace(objectSegment, objectSegment.ToUpperInvariant()),
                valid.Replace(objectSegment, objectId.ToString("N")),
                valid.Replace(objectSegment, Guid.Empty.ToString("D")),
                $"{valid}\u0000",
                $"{valid}\t",
                $"{valid} ",
                $"{valid}\u00e9",
                $"{valid}/%2e%2e",
                $"{valid}/%2f",
                $"{valid}/..%2f",
                $"{valid}?x=1",
                $"{valid}#frag",
                "s3://bucket/" + valid,
                " " + valid,
                valid.ToUpperInvariant(),
                $"{prefix}%2e%2e/tenants/{tenantSegment}/objects/{objectSegment}",
                $"{prefix}./tenants/{tenantSegment}/objects/{objectSegment}",
                $"{prefix}{tenantSegment}/tenants/{tenantSegment}/objects/{objectSegment}",
                ObjectKeyRules.Build(otherTenant, objectId, prefix),
                ObjectKeyRules.Build(tenantId, objectId, spoofPrefix),
            ];
            for (var mutationIndex = 0; mutationIndex < mutations.Length; mutationIndex++)
            {
                var mutation = mutations[mutationIndex];
                totalMutations++;
                try
                {
                    var accepted = builder.EnsureWithinProfile(mutation);
                    acceptedMutations.Add($"#{mutationIndex} '{accepted}' (prefix='{prefix}')");
                }
                catch (ObjectKeyGuardException exception)
                {
                    Assert.Contains(
                        exception.ErrorCode,
                        new[]
                        {
                            ObjectKeyErrorCodes.InvalidFormat,
                            ObjectKeyErrorCodes.OutOfProfile,
                            ObjectKeyErrorCodes.TenantMismatch,
                        });
                }
            }

            Assert.Equal(valid, builder.Build(objectId));
            Assert.Equal(valid, builder.EnsureWithinProfile(valid));
        }

        Assert.True(
            acceptedMutations.Count == 0,
            $"accepted {acceptedMutations.Count}: {string.Join(" | ", acceptedMutations.Take(5))}");
        Assert.True(totalMutations > 250 * 30, $"expected > 7500 mutations, got {totalMutations}");
    }
}
