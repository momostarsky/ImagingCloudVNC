using System.Reflection;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Domain;
using Xunit;

namespace CloudVNA.UnitTests;

/// <summary>CVNA-M1-T04-S01：StorageObject 哈希/版本/ETag 元数据模型与语义边界测试。</summary>
[Trait("Requirement", "CVNA-M1-T04-S01")]
public sealed class StorageObjectMetadataModelTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ObjectId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid ProfileId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset DefaultCreatedAt =
        new(2027, 1, 1, 8, 30, 15, TimeSpan.FromHours(8));

    // SHA-256("") 的标准测试向量。
    private const string Sha256Empty =
        "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string Sha256EmptyBase64 = "47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU=";
    private const string KmsKeyId =
        "arn:aws:kms:ap-southeast-1:123456789012:key/11111111-2222-3333-4444-555555555555";
    private const string SampleETag = "9bb58f26192e4ba00f01e2e7b136bbd8-3";

    // 规范标准 Base64：12 字节 nonce（16 字符）与 16 字节 GCM tag（22 字符 + "=="）。
    private const string ValidNonce = "AAECAwQFBgcICQoL";
    private const string ValidTag = "AAECAwQFBgcICQoLDA0ODw==";

    [Fact]
    public void Create_preserves_metadata_fields_and_derives_rfc9530_digest_from_sha256()
    {
        var createdAt = DefaultCreatedAt.AddTicks(17);
        var storageObject = CreateObject(
            keyPrefix: "hospital-a/prod/",
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionKeyId: KmsKeyId,
            encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
            nonce: ValidNonce,
            tag: ValidTag,
            createdAt: createdAt);

        Assert.Equal(TenantA, storageObject.TenantId);
        Assert.Equal(ObjectId, storageObject.Id);
        Assert.Equal(ProfileId, storageObject.StorageProfileId);
        Assert.Equal("cvna-e1-primary", storageObject.Bucket);
        Assert.Equal(CanonicalKey(TenantA, ObjectId, "hospital-a/prod/"), storageObject.ObjectKey);
        Assert.Equal("3/L4kqtJlcpXroDTDmJ+rmSpXd3dIbrHY+MTRCxf3vjVBH40Nr8X8gdRQBpUMLUo", storageObject.ObjectVersionId);
        Assert.Equal(4096, storageObject.ByteSize);
        Assert.Equal(Sha256Empty, storageObject.Sha256);
        Assert.Equal(SampleETag, storageObject.ETag);
        Assert.NotEqual(storageObject.ETag, storageObject.Sha256);
        Assert.Equal(StorageEncryptionMode.EnvelopeAesGcm, storageObject.EncryptionMode);
        Assert.Equal(KmsKeyId, storageObject.EncryptionKeyId);
        Assert.Equal(StorageObject.EnvelopeAesGcmAlgVersion, storageObject.EncryptionAlgVersion);
        Assert.Equal(ValidNonce, storageObject.Nonce);
        Assert.Equal(ValidTag, storageObject.Tag);
        Assert.Equal(Sha256EmptyBase64, storageObject.ContentSha256Base64);

        var expectedCreatedAt = new DateTimeOffset(2027, 1, 1, 0, 30, 15, TimeSpan.Zero).AddTicks(10);
        Assert.Equal(expectedCreatedAt, storageObject.CreatedAt);
        Assert.Equal(TimeSpan.Zero, storageObject.CreatedAt.Offset);
    }

    [Fact]
    public void ETag_is_transport_reference_only_and_never_substitutes_or_influences_sha256()
    {
        var md5Etag = "d41d8cd98f00b204e9800998ecf8427e";
        var objectWithMd5Etag = CreateObject(eTag: md5Etag);
        var objectWithSameShaDifferentEtag = CreateObject(eTag: "0123456789abcdef0123456789abcdef");

        Assert.Equal(md5Etag, objectWithMd5Etag.ETag);
        Assert.Equal(Sha256Empty, objectWithMd5Etag.Sha256);
        Assert.Equal(Sha256EmptyBase64, objectWithMd5Etag.ContentSha256Base64);
        Assert.Equal(objectWithMd5Etag.ContentSha256Base64, objectWithSameShaDifferentEtag.ContentSha256Base64);
        Assert.NotEqual(objectWithMd5Etag.ETag, objectWithSameShaDifferentEtag.ETag);

        Assert.Throws<ArgumentException>(() => CreateObject(sha256: md5Etag));
        Assert.Throws<ArgumentException>(() => CreateObject(sha256: SampleETag));

        var properties = typeof(StorageObject)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(property => property.Name)
            .ToArray();
        Assert.Contains(nameof(StorageObject.Sha256), properties);
        Assert.Contains(nameof(StorageObject.ETag), properties);
        Assert.Contains(nameof(StorageObject.ContentSha256Base64), properties);
    }

    [Fact]
    public void Sha256_normalizes_hex_to_lowercase_and_rejects_invalid_values()
    {
        var uppercase = Sha256Empty.ToUpperInvariant();

        var storageObject = CreateObject(sha256: uppercase);

        Assert.Equal(Sha256Empty, storageObject.Sha256);
        Assert.Equal(Sha256EmptyBase64, storageObject.ContentSha256Base64);

        string?[] invalidValues =
        [
            null,
            string.Empty,
            new string('a', 63),
            new string('a', 65),
            new string('g', 64),
            " " + new string('a', 63),
            new string('a', 64) + " ",
        ];
        foreach (var invalid in invalidValues)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(sha256: invalid!));
        }
    }

    [Fact]
    public void ETag_rejects_empty_quoted_whitespace_control_and_overlong_values()
    {
        Assert.Equal(new string('a', 256), CreateObject(eTag: new string('a', 256)).ETag);

        string?[] invalidValues =
        [
            null,
            string.Empty,
            "\"quoted-etag\"",
            "etag with space",
            "etag\twith-tab",
            "etag\nwith-newline",
            "etag\u0001control",
            "etag\n",
            "etag\r\n",
            new string('a', 64) + "\n",
            new string('a', 257),
        ];
        foreach (var invalid in invalidValues)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(eTag: invalid!));
        }
    }

    [Fact]
    public void ObjectKey_is_derived_from_selected_profile_prefix_and_bound_to_tenant_and_object_id()
    {
        var unprefixed = CreateObject();
        var prefixed = CreateObject(keyPrefix: "hospital-a/prod/");
        var siblingProfileId = Guid.Parse("55555555-5555-5555-5555-555555555555");
        var siblingProfile = CreateObject(
            profileId: siblingProfileId,
            keyPrefix: "hospital-a/other/");

        Assert.Equal(CanonicalKey(TenantA, ObjectId), unprefixed.ObjectKey);
        Assert.Equal(CanonicalKey(TenantA, ObjectId, "hospital-a/prod/"), prefixed.ObjectKey);
        Assert.Equal(
            CanonicalKey(TenantA, ObjectId, "hospital-a/other/"),
            siblingProfile.ObjectKey);
        Assert.NotEqual(prefixed.ObjectKey, siblingProfile.ObjectKey);
        Assert.StartsWith("hospital-a/prod/", prefixed.ObjectKey, StringComparison.Ordinal);
        Assert.StartsWith("hospital-a/other/", siblingProfile.ObjectKey, StringComparison.Ordinal);
        Assert.Equal(ProfileId, prefixed.StorageProfileId);
        Assert.Equal(siblingProfileId, siblingProfile.StorageProfileId);

        var letterTenant = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
        var letterObject = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
        var lower = CreateObject(
            tenantId: letterTenant,
            id: letterObject,
            keyPrefix: "hospital-a/prod/");
        Assert.Equal(
            $"hospital-a/prod/tenants/{letterTenant:D}/objects/{letterObject:D}",
            lower.ObjectKey);
        Assert.DoesNotContain(
            letterTenant.ToString("D").ToUpperInvariant(),
            lower.ObjectKey,
            StringComparison.Ordinal);

        var maxPrefix = new string('a', 127) + "/";
        Assert.Equal(128, maxPrefix.Length);
        var maxPrefixObject = CreateObject(keyPrefix: maxPrefix);
        Assert.Equal(CanonicalKey(TenantA, ObjectId, maxPrefix), maxPrefixObject.ObjectKey);
        Assert.Equal(217, maxPrefixObject.ObjectKey.Length);

        Assert.Throws<ArgumentNullException>(() => StorageObject.Create(
            null!,
            ObjectId,
            "v1",
            0,
            Sha256Empty,
            SampleETag,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "SSE-KMS:v1",
            null,
            null,
            DefaultCreatedAt));

        Assert.Throws<ArgumentException>(() => CreateObject(tenantId: Guid.Empty));
        Assert.Throws<ArgumentException>(() => CreateObject(id: Guid.Empty));
        Assert.Throws<ArgumentException>(() => CreateObject(profileId: Guid.Empty));

        string[] invalidPrefixes =
        [
            "hospital-a/../",
            "hospital-a//prod/",
            "/tenants/",
            "_bad/",
            "-bad/",
            "hospital-a/_ok/..",
            "hospital-a/prod",
            new string('a', 128) + "/",
        ];
        foreach (var invalidPrefix in invalidPrefixes)
        {
            Assert.ThrowsAny<ArgumentException>(() => CreateObject(keyPrefix: invalidPrefix));
        }
    }

    [Fact]
    public void ObjectVersionId_accepts_cloud_or_internal_versions_and_rejects_invalid_values()
    {
        const string internalVersion = "internal-fixed-v1";
        Assert.Equal(
            "3/L4kqtJlcpXroDTDmJ+rmSpXd3dIbrHY+MTRCxf3vjVBH40Nr8X8gdRQBpUMLUo",
            CreateObject(objectVersionId: "3/L4kqtJlcpXroDTDmJ+rmSpXd3dIbrHY+MTRCxf3vjVBH40Nr8X8gdRQBpUMLUo").ObjectVersionId);
        Assert.Equal(internalVersion, CreateObject(objectVersionId: internalVersion).ObjectVersionId);
        Assert.Equal(new string('v', 1024), CreateObject(objectVersionId: new string('v', 1024)).ObjectVersionId);

        string?[] invalidValues =
        [
            null,
            string.Empty,
            "v 1",
            "v\t1",
            "v\u0001",
            "v1\n",
            "v1\r\n",
            new string('v', 1024) + "\n",
            new string('v', 1025),
        ];
        foreach (var invalid in invalidValues)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(objectVersionId: invalid!));
        }
    }

    [Fact]
    public void Encryption_metadata_enforces_mode_key_reference_and_canonical_envelope_encoding()
    {
        var sseKms = CreateObject(encryptionMode: StorageEncryptionMode.SseKms, nonce: null, tag: null);
        Assert.Equal(StorageEncryptionMode.SseKms, sseKms.EncryptionMode);
        Assert.Null(sseKms.Nonce);
        Assert.Null(sseKms.Tag);

        Assert.Equal("alias/hospital-primary", CreateObject(encryptionKeyId: "alias/hospital-primary").EncryptionKeyId);
        Assert.Equal("local-kek://primary", CreateObject(encryptionKeyId: "local-kek://primary").EncryptionKeyId);

        var envelope = CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
            nonce: ValidNonce,
            tag: ValidTag);
        Assert.Equal(ValidNonce, envelope.Nonce);
        Assert.Equal(ValidTag, envelope.Tag);

        Assert.Throws<ArgumentException>(() => CreateObject(encryptionMode: (StorageEncryptionMode)999));

        // 模式与信封字段配对。
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
            nonce: ValidNonce,
            tag: null));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
            nonce: null,
            tag: ValidTag));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.SseKms, nonce: ValidNonce, tag: null));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.SseKms, nonce: null, tag: ValidTag));

        // 信封算法版本必须明确匹配 AES-256-GCM:v1。
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: "SSE-KMS:v1",
            nonce: ValidNonce,
            tag: ValidTag));

        // 信封字段必须为标准 Base64、精确长度且规范编码；拒绝空串、错误长度、非规范尾部位与空白。
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
            nonce: string.Empty,
            tag: ValidTag));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
            nonce: ValidNonce,
            tag: string.Empty));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
            nonce: "nonce space",
            tag: ValidTag));

        string[] invalidNonces =
        [
            Convert.ToBase64String(new byte[11]),
            Convert.ToBase64String(new byte[13]),
            "AAECAwQFBgcICQo_",
            "AAECAwQFBgcICQoL\n",
            "AAECAwQFBgcICQo!",
        ];
        foreach (var invalidNonce in invalidNonces)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(
                encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
                encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
                nonce: invalidNonce,
                tag: ValidTag));
        }

        string[] invalidTags =
        [
            // 旧测试向量为 17 字节解码，不再满足 16 字节 tag 约束。
            "q83vEjRWeJq83vEjRWeJq84=",
            Convert.ToBase64String(new byte[15]),
            Convert.ToBase64String(new byte[17]),
            "AAECAwQFBgcICQoLDA0ODw",
            "AAECAwQFBgcICQoLDA0ODw==\n",
            "AAECAwQFBgcICQoLDA0ODw-==",
            // 非规范 Base64：末位数据字符含非零填充位，解码相同字节但重编码不同。
            "AAECAwQFBgcICQoLDA0ODx==",
        ];
        foreach (var invalidTag in invalidTags)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(
                encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
                encryptionAlgVersion: StorageObject.EnvelopeAesGcmAlgVersion,
                nonce: ValidNonce,
                tag: invalidTag));
        }

        // 复用 StorageProfile 密钥引用规则：仅接受 KMS ARN/alias 或 local-kek 引用，拒绝原始密钥材料。
        string[] invalidKeyIds =
        [
            " ",
            string.Empty,
            Convert.ToBase64String(new byte[32]),
            new string('a', 64),
            "11111111-2222-3333-4444-555555555555",
            "alias/",
            "arn:aws:kms:ap-southeast-1:123456789012:key/too-short",
            KmsKeyId + "\n",
            "local-kek://",
            "local-kek://../escape",
            "alias/" + new string('a', 512),
            new string('k', 513),
        ];
        foreach (var invalidKeyId in invalidKeyIds)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(encryptionKeyId: invalidKeyId));
        }

        string[] invalidAlgVersions =
        [
            null!,
            string.Empty,
            "1bad space",
            "-leading",
            "SSE-KMS:v1\n",
            new string('a', 65),
        ];
        foreach (var invalidAlgVersion in invalidAlgVersions)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(encryptionAlgVersion: invalidAlgVersion));
        }
    }

    [Fact]
    public void ByteSize_bucket_and_ids_are_validated()
    {
        Assert.Equal(0, CreateObject(byteSize: 0).ByteSize);
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateObject(byteSize: -1));
        Assert.Throws<ArgumentException>(() => CreateObject(bucket: "Bad_Bucket"));
        Assert.Throws<ArgumentException>(() => CreateObject(bucket: "ab"));
        Assert.Throws<ArgumentException>(() => CreateObject(bucket: "valid-bucket\n"));
        Assert.Throws<ArgumentException>(() => CreateObject(tenantId: Guid.Empty));
        Assert.Throws<ArgumentException>(() => CreateObject(id: Guid.Empty));
        Assert.Throws<ArgumentException>(() => CreateObject(profileId: Guid.Empty));
    }

    [Fact]
    public void CreatedAt_requires_value_and_normalizes_to_utc_microseconds()
    {
        var withOffset = new DateTimeOffset(2027, 1, 1, 8, 30, 15, TimeSpan.FromHours(8)).AddTicks(1234567);
        var normalized = CreateObject(createdAt: withOffset).CreatedAt;
        Assert.Equal(TimeSpan.Zero, normalized.Offset);
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 0, 30, 15, TimeSpan.Zero).AddTicks(1234560), normalized);
        Assert.Equal(0, normalized.UtcTicks % 10);

        Assert.Throws<ArgumentException>(() => StorageObject.Create(
            CreateProfile(),
            ObjectId,
            "v1",
            1,
            Sha256Empty,
            SampleETag,
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            "SSE-KMS:v1",
            null,
            null,
            default(DateTimeOffset)));
    }

    [Fact]
    public void Metadata_model_is_tenant_scoped_and_has_no_public_mutators()
    {
        var storageObject = CreateObject();

        Assert.IsAssignableFrom<ITenantScoped>(storageObject);
        var tenantProperty = typeof(StorageObject).GetProperty(nameof(TenantScopedEntity.TenantId));
        Assert.NotNull(tenantProperty);
        Assert.False(tenantProperty.SetMethod?.IsPublic ?? false);

        var declaredProperties = typeof(StorageObject)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.NotEmpty(declaredProperties);
        Assert.All(declaredProperties, property =>
        {
            Assert.True(property.GetMethod?.IsPublic);
            Assert.False(property.SetMethod?.IsPublic ?? false);
        });

        var publicStaticMethods = typeof(StorageObject)
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.Single(publicStaticMethods);
        Assert.Equal(nameof(StorageObject.Create), publicStaticMethods[0].Name);

        var publicInstanceMethods = typeof(StorageObject)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .ToArray();
        Assert.Empty(publicInstanceMethods);
    }

    private static StorageProfile CreateProfile(
        Guid? tenantId = null,
        Guid? profileId = null,
        string bucket = "cvna-e1-primary",
        string keyPrefix = "")
    {
        return StorageProfile.Create(
            tenantId ?? TenantA,
            profileId ?? ProfileId,
            "primary",
            StorageProviderType.S3,
            "https://s3.ap-southeast-1.amazonaws.com",
            "ap-southeast-1",
            bucket,
            keyPrefix,
            "vault://kv/cvna/storage",
            StorageEncryptionMode.SseKms,
            KmsKeyId,
            false,
            true,
            true,
            StorageLifecycleClass.Standard);
    }

    private static StorageObject CreateObject(
        Guid? tenantId = null,
        Guid? id = null,
        Guid? profileId = null,
        string bucket = "cvna-e1-primary",
        string keyPrefix = "",
        string objectVersionId = "3/L4kqtJlcpXroDTDmJ+rmSpXd3dIbrHY+MTRCxf3vjVBH40Nr8X8gdRQBpUMLUo",
        long byteSize = 4096,
        string sha256 = Sha256Empty,
        string eTag = SampleETag,
        StorageEncryptionMode encryptionMode = StorageEncryptionMode.SseKms,
        string encryptionKeyId = KmsKeyId,
        string encryptionAlgVersion = "SSE-KMS:v1",
        string? nonce = null,
        string? tag = null,
        DateTimeOffset? createdAt = null)
    {
        var profile = CreateProfile(tenantId, profileId, bucket, keyPrefix);
        return StorageObject.Create(
            profile,
            id ?? ObjectId,
            objectVersionId,
            byteSize,
            sha256,
            eTag,
            encryptionMode,
            encryptionKeyId,
            encryptionAlgVersion,
            nonce,
            tag,
            createdAt ?? DefaultCreatedAt);
    }

    private static string CanonicalKey(Guid tenantId, Guid objectId, string prefix = "") =>
        $"{prefix}tenants/{tenantId:D}/objects/{objectId:D}";
}
