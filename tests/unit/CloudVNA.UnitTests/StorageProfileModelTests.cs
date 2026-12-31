using System.Reflection;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T01-S03：StorageProfile 单租户归属与密钥引用字段模型测试。</summary>
[Trait("Requirement", "CVNA-M1-T01-S03")]
public sealed class StorageProfileModelTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private const string KmsKeyArn = "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";

    [Fact]
    public void Create_preserves_tenant_ownership_and_active_state_for_valid_profile()
    {
        var id = Guid.NewGuid();
        var profile = CreateProfile(id: id);

        Assert.Equal(TenantA, profile.TenantId);
        Assert.Equal(id, profile.Id);
        Assert.Equal("primary", profile.Name);
        Assert.Equal(StorageLifecycleClass.Standard, profile.LifecycleClass);
        Assert.Equal(StorageProfileStatus.Active, profile.Status);
        Assert.Equal("vault://kv/cvna/s3", profile.CredentialSecretRef);
        Assert.Equal(KmsKeyArn, profile.EncryptionKeyRef);
        Assert.True(profile.ReadEnabled);
        Assert.True(profile.WriteEnabled);
        Assert.True(profile.DefaultForNewObjects);
        Assert.Null(profile.CapacityLimitBytes);
        Assert.Null(profile.ObjectCountLimit);
    }

    [Fact]
    public void Profile_is_tenant_scoped_and_tenant_id_has_no_public_setter()
    {
        var profile = CreateProfile();

        Assert.IsAssignableFrom<ITenantScoped>(profile);
        var property = typeof(StorageProfile).GetProperty(nameof(TenantScopedEntity.TenantId));
        Assert.NotNull(property);
        Assert.False(property.SetMethod?.IsPublic ?? false);
    }

    [Fact]
    public void Profiles_in_two_tenants_remain_isolated_ownership_instances()
    {
        var profileA = CreateProfile();
        var profileB = CreateProfile(tenantId: TenantB);

        Assert.NotEqual(profileA.Id, profileB.Id);
        Assert.Equal(TenantA, profileA.TenantId);
        Assert.Equal(TenantB, profileB.TenantId);
        Assert.NotEqual(profileA.TenantId, profileB.TenantId);
    }

    [Fact]
    public void Create_rejects_empty_tenant_or_empty_profile_id()
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(tenantId: Guid.Empty));
        Assert.Throws<ArgumentException>(() => CreateProfile(id: Guid.Empty));
    }

    [Theory]
    [InlineData(StorageProviderType.AzureBlob)]
    [InlineData(StorageProviderType.Gcs)]
    [InlineData((StorageProviderType)999)]
    public void Create_rejects_non_s3_provider_for_v1(StorageProviderType providerType)
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(providerType: providerType));
    }

    [Fact]
    public void Create_accepts_both_encryption_modes_and_rejects_undefined_mode()
    {
        foreach (var mode in Enum.GetValues<StorageEncryptionMode>())
        {
            var profile = CreateProfile(encryptionMode: mode, encryptionKeyRef: mode == StorageEncryptionMode.SseKms ? KmsKeyArn : "local-kek://cvna-dev");
            Assert.Equal(mode, profile.EncryptionMode);
        }
        Assert.Throws<ArgumentException>(() => CreateProfile(encryptionMode: (StorageEncryptionMode)999));
    }

    [Theory]
    [InlineData(StorageLifecycleClass.Standard)]
    [InlineData(StorageLifecycleClass.InfrequentAccess)]
    [InlineData(StorageLifecycleClass.Archive)]
    public void Create_accepts_defined_lifecycle_classes(StorageLifecycleClass lifecycleClass)
    {
        var profile = CreateProfile(lifecycleClass: lifecycleClass);
        Assert.Equal(lifecycleClass, profile.LifecycleClass);
    }

    [Fact]
    public void Create_rejects_undefined_lifecycle_class()
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(lifecycleClass: (StorageLifecycleClass)999));
    }

    [Fact]
    public void Name_trims_accepts_boundary_length_and_rejects_invalid_values()
    {
        Assert.Equal("primary", CreateProfile(name: "  primary  ").Name);
        Assert.Equal(new string('a', 128), CreateProfile(name: new string('a', 128)).Name);
        Assert.Throws<ArgumentException>(() => CreateProfile(name: "   "));
        Assert.Throws<ArgumentException>(() => CreateProfile(name: new string('a', 129)));
        Assert.Throws<ArgumentException>(() => CreateProfile(name: "bad\u0001name"));
    }

    [Theory]
    [InlineData("https://s3.ap-southeast-1.amazonaws.com")]
    [InlineData("https://s3.ap-southeast-1.amazonaws.com/")]
    [InlineData("http://127.0.0.1:9000")]
    [InlineData("http://localhost:9000/")]
    public void Endpoint_accepts_https_or_loopback_http_and_normalizes_authority(string endpoint)
    {
        var profile = CreateProfile(endpoint: endpoint);
        Assert.StartsWith(endpoint.StartsWith("http://", StringComparison.Ordinal) ? "http://" : "https://", profile.Endpoint, StringComparison.Ordinal);
        Assert.DoesNotContain("/", profile.Endpoint.Replace("://", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://minio.example.com")]
    [InlineData("https://s3.example.com/bucket")]
    [InlineData("https://s3.example.com/?x=1")]
    [InlineData("https://s3.example.com/#frag")]
    [InlineData("https://user:pass@s3.example.com")]
    [InlineData("ftp://s3.example.com")]
    [InlineData("not-a-uri")]
    [InlineData("")]
    [InlineData(null)]
    public void Endpoint_rejects_noncompliant_values(string? endpoint)
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(endpoint: endpoint!));
    }

    [Fact]
    public void Endpoint_rejects_overlong_value()
    {
        var endpoint = "https://s3.example.com/" + new string('a', 2048);
        Assert.Throws<ArgumentException>(() => CreateProfile(endpoint: endpoint));
    }

    [Theory]
    [InlineData("ap-southeast-1")]
    [InlineData("us-east-1")]
    [InlineData("eu-west-2")]
    public void Region_accepts_valid_region(string region)
    {
        Assert.Equal(region, CreateProfile(region: region).Region);
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("US-EAST-1")]
    [InlineData("-us-east-1")]
    [InlineData("us-east-1-")]
    [InlineData("us_east_1")]
    public void Region_rejects_invalid_values(string region)
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(region: region));
    }

    [Theory]
    [InlineData("cvna-e1-primary")]
    [InlineData("abc")]
    [InlineData("bucket.name-01")]
    public void BucketName_accepts_valid_names(string bucketName)
    {
        Assert.Equal(bucketName, CreateProfile(bucketName: bucketName).BucketName);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("UPPERCASE")]
    [InlineData("bucket_name")]
    [InlineData("bad..bucket")]
    [InlineData("192.168.1.1")]
    [InlineData("-badstart")]
    [InlineData("badend-")]
    public void BucketName_rejects_invalid_names(string bucketName)
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(bucketName: bucketName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hospital-a/prod/")]
    [InlineData("tenant_01/region-1/")]
    public void KeyPrefix_accepts_empty_or_trailing_slash_relative_prefix(string keyPrefix)
    {
        Assert.Equal(keyPrefix, CreateProfile(keyPrefix: keyPrefix).KeyPrefix);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/leading/")]
    [InlineData("missing-trailing")]
    [InlineData("a//b/")]
    [InlineData("a/../b/")]
    [InlineData("bad space/")]
    [InlineData("_leading/")]
    public void KeyPrefix_rejects_invalid_values(string? keyPrefix)
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(keyPrefix: keyPrefix!));
    }

    [Fact]
    public void KeyPrefix_rejects_overlong_value()
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(keyPrefix: new string('a', 128) + "/"));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void Active_read_write_flags_accept_all_read_or_write_combinations(bool readEnabled, bool writeEnabled, bool defaultForNewObjects)
    {
        var profile = CreateProfile(readEnabled: readEnabled, writeEnabled: writeEnabled, defaultForNewObjects: defaultForNewObjects);
        Assert.Equal(readEnabled, profile.ReadEnabled);
        Assert.Equal(writeEnabled, profile.WriteEnabled);
        Assert.Equal(defaultForNewObjects, profile.DefaultForNewObjects);
    }

    [Fact]
    public void Active_flags_reject_no_read_no_write_and_default_without_write()
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(readEnabled: false, writeEnabled: false, defaultForNewObjects: false));
        Assert.Throws<ArgumentException>(() => CreateProfile(readEnabled: true, writeEnabled: false, defaultForNewObjects: true));
    }

    [Fact]
    public void Capacity_and_object_limits_accept_null_or_positive_and_reject_non_positive()
    {
        var bounded = CreateProfile(capacityLimitBytes: 1, objectCountLimit: 1);
        Assert.Equal(1, bounded.CapacityLimitBytes);
        Assert.Equal(1, bounded.ObjectCountLimit);
        Assert.Throws<ArgumentException>(() => CreateProfile(capacityLimitBytes: 0));
        Assert.Throws<ArgumentException>(() => CreateProfile(capacityLimitBytes: -1));
        Assert.Throws<ArgumentException>(() => CreateProfile(objectCountLimit: 0));
        Assert.Throws<ArgumentException>(() => CreateProfile(objectCountLimit: -10));
    }

    [Theory]
    [InlineData("vault://kv/cvna/s3")]
    [InlineData("secret://storage/profile/a")]
    [InlineData("env://CVNA_STORAGE_SECRET_REF")]
    public void CredentialSecretRef_accepts_reference_schemes_only(string reference)
    {
        Assert.Equal(reference, CreateProfile(credentialSecretRef: reference).CredentialSecretRef);
    }

    [Theory]
    [InlineData("")]
    [InlineData("AKIAIOSFODNN7EXAMPLE")]
    [InlineData("wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY")]
    [InlineData("https://vault.example.com/secret")]
    [InlineData("vault://kv/cvna/s3?token=plain")]
    [InlineData("vault://user:pass@kv/cvna/s3")]
    [InlineData("vault://kv/cvna/s3#frag")]
    [InlineData("vault://")]
    public void CredentialSecretRef_rejects_plaintext_or_noncompliant_reference(string reference)
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(credentialSecretRef: reference));
    }

    [Fact]
    public void CredentialSecretRef_rejects_control_characters_and_overlong_values()
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(credentialSecretRef: "vault://kv/\u0001secret"));
        Assert.Throws<ArgumentException>(() => CreateProfile(credentialSecretRef: "vault://kv/" + new string('a', 512)));
    }

    [Theory]
    [InlineData(KmsKeyArn)]
    [InlineData("arn:aws:kms:eu-west-2:123456789012:alias/cvna-primary")]
    [InlineData("alias/cvna-primary")]
    [InlineData("local-kek://cvna-dev-01")]
    public void EncryptionKeyRef_accepts_kms_or_local_kek_references_only(string reference)
    {
        Assert.Equal(reference, CreateProfile(encryptionKeyRef: reference).EncryptionKeyRef);
    }

    [Theory]
    [InlineData("")]
    [InlineData("super-secret-plaintext-key")]
    [InlineData("AKIAIOSFODNN7EXAMPLE")]
    [InlineData("local-kek://")]
    [InlineData("local-kek://bad/name")]
    [InlineData("arn:aws:kms:eu-west-2:12345:key/11111111-2222-3333-4444-555555555555")]
    [InlineData("arn:aws:kms:eu-west-2:123456789012:alias/")]
    [InlineData("projects/p/keys/1")]
    public void EncryptionKeyRef_rejects_plaintext_or_noncompliant_reference(string reference)
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(encryptionKeyRef: reference));
    }

    [Fact]
    public void EncryptionKeyRef_rejects_control_characters_and_overlong_values()
    {
        Assert.Throws<ArgumentException>(() => CreateProfile(encryptionKeyRef: "alias/cvna\u0001"));
        Assert.Throws<ArgumentException>(() => CreateProfile(encryptionKeyRef: "alias/" + new string('a', 512)));
    }

    [Fact]
    public void Public_model_surface_has_no_plaintext_credential_or_key_material_properties()
    {
        var properties = typeof(StorageProfile)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .ToArray();
        var names = properties.Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        string[] expected =
        [
            "BucketName", "CapacityLimitBytes", "CredentialSecretRef", "DefaultForNewObjects", "EncryptionKeyRef",
            "EncryptionMode", "Endpoint", "Id", "KeyPrefix", "LifecycleClass", "Name", "ObjectCountLimit",
            "ProviderType", "ReadEnabled", "Region", "Status", "TenantId", "WriteEnabled",
        ];
        string[] forbidden =
        [
            "AccessKey", "AccessKeyId", "SecretKey", "SecretAccessKey", "Password", "SessionToken",
            "CredentialJson", "CredentialBlob", "EncryptionKeyPlaintext", "KmsPlaintextKey",
        ];

        Assert.Equal(expected, names);
        Assert.Contains(nameof(StorageProfile.CredentialSecretRef), names);
        Assert.Contains(nameof(StorageProfile.EncryptionKeyRef), names);
        Assert.DoesNotContain(names, name => forbidden.Contains(name, StringComparer.OrdinalIgnoreCase));
        Assert.All(properties, property => Assert.False(property.SetMethod?.IsPublic ?? false));
        Assert.DoesNotContain(properties, property => property.PropertyType == typeof(byte[]));
        var profile = CreateProfile();
        Assert.StartsWith("vault://", profile.CredentialSecretRef, StringComparison.Ordinal);
        Assert.StartsWith("arn:aws:kms:", profile.EncryptionKeyRef, StringComparison.Ordinal);
    }

    private static StorageProfile CreateProfile(
        Guid? tenantId = null,
        Guid? id = null,
        string name = "primary",
        StorageProviderType providerType = StorageProviderType.S3,
        string endpoint = "https://s3.ap-southeast-1.amazonaws.com",
        string region = "ap-southeast-1",
        string bucketName = "cvna-e1-primary",
        string keyPrefix = "hospital-a/prod/",
        string credentialSecretRef = "vault://kv/cvna/s3",
        StorageEncryptionMode encryptionMode = StorageEncryptionMode.SseKms,
        string encryptionKeyRef = KmsKeyArn,
        bool defaultForNewObjects = true,
        bool readEnabled = true,
        bool writeEnabled = true,
        StorageLifecycleClass lifecycleClass = StorageLifecycleClass.Standard,
        long? capacityLimitBytes = null,
        long? objectCountLimit = null) =>
        StorageProfile.Create(
            tenantId ?? TenantA,
            id ?? Guid.NewGuid(),
            name,
            providerType,
            endpoint,
            region,
            bucketName,
            keyPrefix,
            credentialSecretRef,
            encryptionMode,
            encryptionKeyRef,
            defaultForNewObjects,
            readEnabled,
            writeEnabled,
            lifecycleClass,
            capacityLimitBytes,
            objectCountLimit);
}
