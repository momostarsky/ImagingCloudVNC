using System.Reflection;
using System.Text;
using CloudVNA.Modules.Storage.Application.Encryption;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T05-S01：加密接口契约、Profile 密钥引用解析与未配置密钥 fail-closed 测试。</summary>
[Trait("Requirement", "CVNA-M1-T05-S01")]
public sealed class StorageEncryptionContractTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ProfileId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ObjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private const string KmsKeyArn = "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";
    private const string KmsAliasArn = "arn:aws:kms:eu-west-2:123456789012:alias/cvna-primary";

    [Theory]
    [InlineData(KmsKeyArn, StorageEncryptionKeyKind.AwsKmsKey)]
    [InlineData(KmsAliasArn, StorageEncryptionKeyKind.AwsKmsAlias)]
    [InlineData("alias/cvna-primary", StorageEncryptionKeyKind.AwsKmsAlias)]
    public void Resolve_parses_kms_reference_for_sse_kms_profile(string keyRef, StorageEncryptionKeyKind expectedKind)
    {
        var profile = CreateProfile(StorageEncryptionMode.SseKms, keyRef);

        var resolved = StorageEncryptionKeyResolver.Resolve(profile);

        Assert.Equal(StorageEncryptionMode.SseKms, resolved.Mode);
        Assert.Equal(expectedKind, resolved.Kind);
        Assert.Equal(keyRef, resolved.KeyId);
        Assert.True(resolved.IsKmsBacked);
    }

    [Theory]
    [InlineData("local-kek://cvna-dev-01", StorageEncryptionKeyKind.LocalKek, false)]
    [InlineData(KmsKeyArn, StorageEncryptionKeyKind.AwsKmsKey, true)]
    [InlineData("alias/cvna-envelope", StorageEncryptionKeyKind.AwsKmsAlias, true)]
    public void Resolve_parses_envelope_profile_with_kms_or_local_kek_reference(
        string keyRef, StorageEncryptionKeyKind expectedKind, bool expectedKmsBacked)
    {
        var profile = CreateProfile(StorageEncryptionMode.EnvelopeAesGcm, keyRef);

        var resolved = StorageEncryptionKeyResolver.Resolve(profile);

        Assert.Equal(StorageEncryptionMode.EnvelopeAesGcm, resolved.Mode);
        Assert.Equal(expectedKind, resolved.Kind);
        Assert.Equal(keyRef, resolved.KeyId);
        Assert.Equal(expectedKmsBacked, resolved.IsKmsBacked);
    }

    [Theory]
    [InlineData(StorageEncryptionMode.SseKms, null)]
    [InlineData(StorageEncryptionMode.SseKms, "")]
    [InlineData(StorageEncryptionMode.SseKms, "   ")]
    [InlineData(StorageEncryptionMode.EnvelopeAesGcm, null)]
    [InlineData(StorageEncryptionMode.EnvelopeAesGcm, "")]
    [InlineData(StorageEncryptionMode.EnvelopeAesGcm, "\t\n")]
    public void Parse_fails_closed_when_key_reference_is_not_configured(
        StorageEncryptionMode mode, string? encryptionKeyRef)
    {
        var exception = Assert.Throws<StorageEncryptionConfigurationException>(
            () => StorageEncryptionKeyResolver.Parse(mode, encryptionKeyRef));

        Assert.Equal(StorageEncryptionConfigurationException.KeyNotConfigured, exception.ErrorCode);
    }

    [Theory]
    [InlineData(999, KmsKeyArn)]
    [InlineData(-1, "local-kek://cvna-dev")]
    [InlineData(999, null)]
    public void Parse_fails_closed_when_encryption_mode_is_undefined(int rawMode, string? encryptionKeyRef)
    {
        var exception = Assert.Throws<StorageEncryptionConfigurationException>(
            () => StorageEncryptionKeyResolver.Parse((StorageEncryptionMode)rawMode, encryptionKeyRef));

        Assert.Equal(StorageEncryptionConfigurationException.ModeInvalid, exception.ErrorCode);
    }

    [Theory]
    [InlineData("super-secret-plaintext-key")]
    [InlineData("AKIAIOSFODNN7EXAMPLE")]
    [InlineData("wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY")]
    [InlineData("11111111-2222-3333-4444-555555555555")]
    [InlineData("local-kek://")]
    [InlineData("local-kek://bad/name")]
    [InlineData("local-kek://cvna key")]
    [InlineData("arn:aws:kms:eu-west-2:12345:key/11111111-2222-3333-4444-555555555555")]
    [InlineData("arn:aws:kms:eu-west-2:123456789012:alias/")]
    [InlineData("projects/p/keys/1")]
    [InlineData("alias/")]
    [InlineData("alias/cvna\u0001")]
    [InlineData("local-kek://cvna-dev\n")]
    [InlineData(" arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555")]
    public void Parse_rejects_non_reference_or_malformed_inputs_fail_closed(string encryptionKeyRef)
    {
        foreach (var mode in Enum.GetValues<StorageEncryptionMode>())
        {
            var exception = Assert.Throws<StorageEncryptionConfigurationException>(
                () => StorageEncryptionKeyResolver.Parse(mode, encryptionKeyRef));
            Assert.Equal(StorageEncryptionConfigurationException.KeyInvalid, exception.ErrorCode);
        }
    }

    [Fact]
    public void Parse_rejects_plaintext_like_base64_or_overlong_references_fail_closed()
    {
        var base64Key = Convert.ToBase64String(Enumerable.Repeat((byte)0x5A, 32).ToArray());
        foreach (var mode in Enum.GetValues<StorageEncryptionMode>())
        {
            var base64Error = Assert.Throws<StorageEncryptionConfigurationException>(
                () => StorageEncryptionKeyResolver.Parse(mode, base64Key));
            Assert.Equal(StorageEncryptionConfigurationException.KeyInvalid, base64Error.ErrorCode);

            var overlong = "alias/" + new string('a', 129);
            var overlongError = Assert.Throws<StorageEncryptionConfigurationException>(
                () => StorageEncryptionKeyResolver.Parse(mode, overlong));
            Assert.Equal(StorageEncryptionConfigurationException.KeyInvalid, overlongError.ErrorCode);

            var huge = new string('x', StorageEncryptionKeyReference.MaxKeyIdLength + 1);
            var hugeError = Assert.Throws<StorageEncryptionConfigurationException>(
                () => StorageEncryptionKeyResolver.Parse(mode, huge));
            Assert.Equal(StorageEncryptionConfigurationException.KeyInvalid, hugeError.ErrorCode);
        }
    }

    [Fact]
    public void Sse_kms_with_local_kek_fails_closed_at_resolver_and_reference_constructor()
    {
        var profile = CreateProfile(StorageEncryptionMode.SseKms, "local-kek://cvna-dev-01");

        var exception = Assert.Throws<StorageEncryptionConfigurationException>(
            () => StorageEncryptionKeyResolver.Resolve(profile));
        Assert.Equal(StorageEncryptionConfigurationException.KeyModeMismatch, exception.ErrorCode);

        Assert.Throws<ArgumentException>(() => new StorageEncryptionKeyReference(
            StorageEncryptionMode.SseKms, StorageEncryptionKeyKind.LocalKek, "local-kek://cvna-dev-01"));
    }

    [Fact]
    public void Resolve_requires_profile_and_rejects_undefined_profile_mode()
    {
        Assert.Throws<ArgumentNullException>(() => StorageEncryptionKeyResolver.Resolve(null!));
        var profile = CreateProfile(StorageEncryptionMode.EnvelopeAesGcm, "local-kek://cvna-dev-01");
        Assert.Equal(
            new StorageEncryptionKeyReference(
                StorageEncryptionMode.EnvelopeAesGcm, StorageEncryptionKeyKind.LocalKek, "local-kek://cvna-dev-01"),
            StorageEncryptionKeyResolver.Resolve(profile));
    }

    [Fact]
    public void Key_reference_constructor_rejects_undefined_kind_or_invalid_key_id()
    {
        Assert.Throws<ArgumentException>(() => new StorageEncryptionKeyReference(
            (StorageEncryptionMode)999, StorageEncryptionKeyKind.AwsKmsKey, KmsKeyArn));
        Assert.Throws<ArgumentException>(() => new StorageEncryptionKeyReference(
            StorageEncryptionMode.SseKms, (StorageEncryptionKeyKind)999, KmsKeyArn));
        Assert.Throws<ArgumentException>(() => new StorageEncryptionKeyReference(
            StorageEncryptionMode.SseKms, StorageEncryptionKeyKind.AwsKmsKey, " "));
        Assert.Throws<ArgumentException>(() => new StorageEncryptionKeyReference(
            StorageEncryptionMode.SseKms, StorageEncryptionKeyKind.AwsKmsKey, "alias/bad\tname"));
        Assert.Throws<ArgumentException>(() => new StorageEncryptionKeyReference(
            StorageEncryptionMode.SseKms, StorageEncryptionKeyKind.AwsKmsKey,
            new string('a', StorageEncryptionKeyReference.MaxKeyIdLength + 1)));
    }

    [Fact]
    public void Aad_canonical_binding_is_deterministic_and_distinct_per_object_or_tenant_or_profile()
    {
        var aad = new ObjectEncryptionAad(TenantA, ProfileId, ObjectId);
        var expected = $"{TenantA:D}/{ProfileId:D}/{ObjectId:D}";

        Assert.Equal(expected, aad.CanonicalValue);
        Assert.Equal(expected, aad.ToString());
        Assert.Equal(Encoding.UTF8.GetBytes(expected), aad.ToCanonicalBytes());
        Assert.Equal(aad, new ObjectEncryptionAad(TenantA, ProfileId, ObjectId));
        Assert.Equal(aad.GetHashCode(), new ObjectEncryptionAad(TenantA, ProfileId, ObjectId).GetHashCode());
        Assert.NotEqual(aad.CanonicalValue, new ObjectEncryptionAad(Guid.NewGuid(), ProfileId, ObjectId).CanonicalValue);
        Assert.NotEqual(aad.CanonicalValue, new ObjectEncryptionAad(TenantA, Guid.NewGuid(), ObjectId).CanonicalValue);
        Assert.NotEqual(aad.CanonicalValue, new ObjectEncryptionAad(TenantA, ProfileId, Guid.NewGuid()).CanonicalValue);
        Assert.Equal(expected, aad.CanonicalValue);

        var context = aad.ToKmsEncryptionContext();
        Assert.Equal(3, context.Count);
        Assert.Equal(TenantA.ToString("D"), context["tenantId"]);
        Assert.Equal(ProfileId.ToString("D"), context["storageProfileId"]);
        Assert.Equal(ObjectId.ToString("D"), context["objectId"]);
    }

    [Fact]
    public void Aad_rejects_empty_tenant_profile_or_object_ids()
    {
        Assert.Throws<ArgumentException>(() => new ObjectEncryptionAad(Guid.Empty, ProfileId, ObjectId));
        Assert.Throws<ArgumentException>(() => new ObjectEncryptionAad(TenantA, Guid.Empty, ObjectId));
        Assert.Throws<ArgumentException>(() => new ObjectEncryptionAad(TenantA, ProfileId, Guid.Empty));
    }

    [Fact]
    public void Envelope_metadata_enforces_aes_256_gcm_v1_fields_and_canonical_base64()
    {
        var nonce = Convert.ToBase64String(Enumerable.Range(1, StorageObject.EnvelopeNonceByteLength).Select(i => (byte)i).ToArray());
        var tag = Convert.ToBase64String(Enumerable.Range(1, StorageObject.EnvelopeTagByteLength).Select(i => (byte)i).ToArray());
        var metadata = new EnvelopeEncryptionMetadata(
            KmsKeyArn, StorageObject.EnvelopeAesGcmAlgVersion, nonce, tag);
        Assert.Equal(KmsKeyArn, metadata.KeyId);
        Assert.Equal(StorageObject.EnvelopeAesGcmAlgVersion, metadata.AlgorithmVersion);

        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(" ", metadata.AlgorithmVersion, nonce, tag));
        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(
            new string('k', StorageObject.EncryptionKeyIdMaxLength + 1), metadata.AlgorithmVersion, nonce, tag));
        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(
            KmsKeyArn, "AES-256-GCM:v2", nonce, tag));
        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(KmsKeyArn, metadata.AlgorithmVersion, "", tag));
        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(KmsKeyArn, metadata.AlgorithmVersion, nonce, "***"));
        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(
            KmsKeyArn, metadata.AlgorithmVersion, Convert.ToBase64String(new byte[16]), tag));
        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(
            KmsKeyArn, metadata.AlgorithmVersion, nonce, Convert.ToBase64String(new byte[12])));
        Assert.Throws<ArgumentException>(() => new EnvelopeEncryptionMetadata(
            KmsKeyArn, metadata.AlgorithmVersion, nonce + " ", tag));
    }

    [Fact]
    public void Kms_data_key_zeroizes_plaintext_on_dispose_and_redacts_to_string()
    {
        var wrappedKey = Convert.ToBase64String(Enumerable.Repeat((byte)0x33, 64).ToArray());
        var envelope = new KmsDataKeyEnvelope(wrappedKey, KmsKeyArn, "v7");
        var plaintext = Enumerable.Repeat((byte)0xAB, KmsDataKey.PlaintextKeyBytes).ToArray();

        var dataKey = new KmsDataKey(plaintext, envelope);
        Assert.Equal(envelope, dataKey.Envelope);
        Assert.Equal(32, dataKey.PlaintextKey.Length);
        Assert.Equal((byte)0xAB, dataKey.PlaintextKey.Span[0]);
        var text = dataKey.ToString();
        Assert.Contains("REDACTED", text, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(plaintext), text, StringComparison.Ordinal);
        Assert.DoesNotContain("ABAB", text, StringComparison.Ordinal);

        dataKey.Dispose();
        dataKey.Dispose();
        Assert.All(plaintext, value => Assert.Equal((byte)0, value));
        Assert.Throws<ObjectDisposedException>(() => _ = dataKey.PlaintextKey);
    }

    [Fact]
    public void Kms_data_key_and_envelope_reject_invalid_values()
    {
        var envelope = new KmsDataKeyEnvelope(Convert.ToBase64String(new byte[64]), KmsKeyArn);
        Assert.Null(new KmsDataKeyEnvelope(Convert.ToBase64String(new byte[64]), KmsKeyArn, " ").KeyVersion);
        Assert.Throws<ArgumentException>(() => new KmsDataKeyEnvelope("not-base64", KmsKeyArn));
        Assert.Throws<ArgumentException>(() => new KmsDataKeyEnvelope(Convert.ToBase64String(new byte[64]) + " ", KmsKeyArn));
        Assert.Throws<ArgumentException>(() => new KmsDataKeyEnvelope(" ", KmsKeyArn));
        Assert.Throws<ArgumentException>(() => new KmsDataKeyEnvelope(Convert.ToBase64String(new byte[64]), " "));
        Assert.Throws<ArgumentException>(() => new KmsDataKey(
            new byte[64], new KmsDataKeyEnvelope(Convert.ToBase64String(new byte[64]), KmsKeyArn, "bad\tversion")));
        Assert.Throws<ArgumentException>(() => new KmsDataKey(new byte[31], envelope));
        Assert.Throws<ArgumentException>(() => new KmsDataKey(new byte[33], envelope));
        Assert.Throws<ArgumentException>(() => new KmsDataKey(null!, envelope));
        Assert.Throws<ArgumentNullException>(() => new KmsDataKey(new byte[32], null!));
        var descriptor = new KmsKeyDescriptor(KmsKeyArn, "  ");
        Assert.Null(descriptor.KeyVersion);
        Assert.Equal("v7", new KmsKeyDescriptor(KmsKeyArn, "v7").KeyVersion);
        Assert.Throws<ArgumentException>(() => new KmsKeyDescriptor(" "));
        Assert.Throws<ArgumentException>(() => new KmsKeyDescriptor(KmsKeyArn, "bad\u0001"));
    }

    [Fact]
    public void Encryption_contract_surface_is_provider_neutral_and_has_no_secret_material_properties()
    {
        var assembly = typeof(IKmsProvider).Assembly;
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), name =>
            name.Name is not null && name.Name.Contains("AWSSDK", StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(typeof(StorageEncryptionIntegrityException));
        Assert.True(typeof(IKmsProvider).IsInterface);
        Assert.True(typeof(IObjectEnvelopeEncryptor).IsInterface);
        Assert.Equal(3, typeof(IKmsProvider).GetMethods().Count(method => method.DeclaringType == typeof(IKmsProvider)));
        Assert.Equal(2, typeof(IObjectEnvelopeEncryptor).GetMethods()
            .Count(method => method.DeclaringType == typeof(IObjectEnvelopeEncryptor)));
        Assert.Contains(typeof(IKmsProvider).GetMethods(), method => method.Name == "DescribeKeyAsync");
        Assert.Contains(typeof(IKmsProvider).GetMethods(), method => method.Name == "GenerateDataKeyAsync");
        Assert.Contains(typeof(IKmsProvider).GetMethods(), method => method.Name == "DecryptDataKeyAsync");
        Assert.Contains(typeof(IObjectEnvelopeEncryptor).GetMethods(), method => method.Name == "EncryptAsync");
        Assert.Contains(typeof(IObjectEnvelopeEncryptor).GetMethods(), method => method.Name == "DecryptAsync");

        var referenceProperties = typeof(StorageEncryptionKeyReference)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance);
        Assert.DoesNotContain(referenceProperties, property =>
            property.Name.Contains("Secret", StringComparison.OrdinalIgnoreCase)
            || property.Name.Contains("Plaintext", StringComparison.OrdinalIgnoreCase)
            || property.PropertyType == typeof(byte[]));
    }

    private static StorageProfile CreateProfile(StorageEncryptionMode mode, string encryptionKeyRef) =>
        StorageProfile.Create(
            TenantA,
            ProfileId,
            "primary",
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            "cvna-e1-primary",
            "hospital-a/prod/",
            "vault://kv/cvna/s3",
            mode,
            encryptionKeyRef,
            defaultForNewObjects: true,
            readEnabled: true,
            writeEnabled: true,
            StorageLifecycleClass.Standard);
}
