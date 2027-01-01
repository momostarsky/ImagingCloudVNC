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

    [Fact]
    public void Create_preserves_metadata_fields_and_derives_rfc9530_digest_from_sha256()
    {
        var createdAt = DefaultCreatedAt.AddTicks(17);
        var storageObject = CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionKeyId: KmsKeyId,
            encryptionAlgVersion: "AES-256-GCM:v1",
            nonce: "AAECAwQFBgcICQoL",
            tag: "q83vEjRWeJq83vEjRWeJq84=",
            createdAt: createdAt);

        Assert.Equal(TenantA, storageObject.TenantId);
        Assert.Equal(ObjectId, storageObject.Id);
        Assert.Equal(ProfileId, storageObject.StorageProfileId);
        Assert.Equal("cvna-e1-primary", storageObject.Bucket);
        Assert.Equal(CanonicalKey(TenantA, ObjectId), storageObject.ObjectKey);
        Assert.Equal("3/L4kqtJlcpXroDTDmJ+rmSpXd3dIbrHY+MTRCxf3vjVBH40Nr8X8gdRQBpUMLUo", storageObject.ObjectVersionId);
        Assert.Equal(4096, storageObject.ByteSize);
        Assert.Equal(Sha256Empty, storageObject.Sha256);
        Assert.Equal(SampleETag, storageObject.ETag);
        Assert.NotEqual(storageObject.ETag, storageObject.Sha256);
        Assert.Equal(StorageEncryptionMode.EnvelopeAesGcm, storageObject.EncryptionMode);
        Assert.Equal(KmsKeyId, storageObject.EncryptionKeyId);
        Assert.Equal("AES-256-GCM:v1", storageObject.EncryptionAlgVersion);
        Assert.Equal("AAECAwQFBgcICQoL", storageObject.Nonce);
        Assert.Equal("q83vEjRWeJq83vEjRWeJq84=", storageObject.Tag);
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
            new string('a', 257),
        ];
        foreach (var invalid in invalidValues)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(eTag: invalid!));
        }
    }

    [Fact]
    public void ObjectKey_must_be_canonical_for_tenant_and_object_id()
    {
        var prefixedKey = CanonicalKey(TenantA, ObjectId, "hospital-a/prod/");
        var unprefixedKey = CanonicalKey(TenantA, ObjectId);

        Assert.Equal(prefixedKey, CreateObject(objectKey: prefixedKey).ObjectKey);
        Assert.Equal(unprefixedKey, CreateObject(objectKey: unprefixedKey).ObjectKey);

        var wrongTenant = CanonicalKey(TenantB, ObjectId);
        var wrongObjectId = CanonicalKey(TenantA, Guid.NewGuid());
        var letterTenant = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
        var letterObject = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb");
        var uppercaseUuid =
            $"hospital-a/prod/tenants/{letterTenant.ToString("D").ToUpperInvariant()}/objects/{letterObject:D}";
        var traversal = $"hospital-a/../tenants/{TenantA:D}/objects/{ObjectId:D}";
        var doubleSlash = $"hospital-a//tenants/{TenantA:D}/objects/{ObjectId:D}";
        var leadingSlash = $"/tenants/{TenantA:D}/objects/{ObjectId:D}";
        var trailingSlash = $"{CanonicalKey(TenantA, ObjectId)}/";
        var overlongPrefix = new string('a', 129) + "/";
        var overlongKey = $"{overlongPrefix}tenants/{TenantA:D}/objects/{ObjectId:D}";

        Assert.Throws<ArgumentException>(() => CreateObject(objectKey: wrongTenant));
        Assert.Throws<ArgumentException>(() => CreateObject(objectKey: wrongObjectId));
        Assert.Throws<ArgumentException>(() => CreateObject(
            tenantId: letterTenant,
            id: letterObject,
            objectKey: uppercaseUuid));
        Assert.Throws<ArgumentException>(() => CreateObject(objectKey: trailingSlash));
        Assert.Throws<ArgumentException>(() => CreateObject(objectKey: string.Empty));
        foreach (var invalid in new[] { traversal, doubleSlash, leadingSlash, overlongKey })
        {
            var exception = Assert.Throws<ObjectKeyGuardException>(() => CreateObject(objectKey: invalid));
            Assert.False(string.IsNullOrWhiteSpace(exception.ErrorCode));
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
            new string('v', 1025),
        ];
        foreach (var invalid in invalidValues)
        {
            Assert.Throws<ArgumentException>(() => CreateObject(objectVersionId: invalid!));
        }
    }

    [Fact]
    public void Encryption_metadata_enforces_mode_and_envelope_field_pairing()
    {
        var sseKms = CreateObject(encryptionMode: StorageEncryptionMode.SseKms, nonce: null, tag: null);
        Assert.Equal(StorageEncryptionMode.SseKms, sseKms.EncryptionMode);
        Assert.Null(sseKms.Nonce);
        Assert.Null(sseKms.Tag);

        var envelope = CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm,
            encryptionAlgVersion: "AES-256-GCM:v1",
            nonce: "AAECAwQFBgcICQoL",
            tag: "q83vEjRWeJq83vEjRWeJq84=");
        Assert.Equal("AAECAwQFBgcICQoL", envelope.Nonce);
        Assert.Equal("q83vEjRWeJq83vEjRWeJq84=", envelope.Tag);

        Assert.Throws<ArgumentException>(() => CreateObject(encryptionMode: (StorageEncryptionMode)999));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm, nonce: null, tag: "tag"));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm, nonce: "nonce", tag: null));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.SseKms, nonce: "nonce", tag: null));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.SseKms, nonce: null, tag: "tag"));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm, nonce: "", tag: "tag"));
        Assert.Throws<ArgumentException>(() => CreateObject(
            encryptionMode: StorageEncryptionMode.EnvelopeAesGcm, nonce: "nonce space", tag: "tag"));
        Assert.Throws<ArgumentException>(() => CreateObject(encryptionKeyId: " "));
        Assert.Throws<ArgumentException>(() => CreateObject(encryptionKeyId: new string('k', 513)));
        Assert.Throws<ArgumentException>(() => CreateObject(encryptionAlgVersion: "1bad space"));
        Assert.Throws<ArgumentException>(() => CreateObject(encryptionAlgVersion: "-leading"));
        Assert.Throws<ArgumentException>(() => CreateObject(encryptionAlgVersion: new string('a', 65)));
    }

    [Fact]
    public void ByteSize_bucket_and_ids_are_validated()
    {
        Assert.Equal(0, CreateObject(byteSize: 0).ByteSize);
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateObject(byteSize: -1));
        Assert.Throws<ArgumentException>(() => CreateObject(bucket: "Bad_Bucket"));
        Assert.Throws<ArgumentException>(() => CreateObject(bucket: "ab"));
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
            TenantA,
            ObjectId,
            ProfileId,
            "cvna-e1-primary",
            CanonicalKey(TenantA, ObjectId),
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

    private static StorageObject CreateObject(
        Guid? tenantId = null,
        Guid? id = null,
        Guid? profileId = null,
        string bucket = "cvna-e1-primary",
        string? objectKey = null,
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
        var actualTenantId = tenantId ?? TenantA;
        var actualObjectId = id ?? ObjectId;
        var actualKey = objectKey ?? CanonicalKey(actualTenantId, actualObjectId);
        return StorageObject.Create(
            actualTenantId,
            actualObjectId,
            profileId ?? ProfileId,
            bucket,
            actualKey,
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
