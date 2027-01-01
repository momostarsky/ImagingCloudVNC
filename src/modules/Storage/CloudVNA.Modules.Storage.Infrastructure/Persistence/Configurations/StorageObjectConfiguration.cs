using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Storage.Infrastructure.Persistence.Configurations;

public sealed class StorageObjectConfiguration : IEntityTypeConfiguration<StorageObject>
{
    public void Configure(EntityTypeBuilder<StorageObject> builder)
    {
        builder.ToTable("storage_object", "storage", table =>
        {
            table.HasCheckConstraint("ck_storage_object_byte_size", "\"byte_size\" >= 0");
            table.HasCheckConstraint("ck_storage_object_sha256", "\"sha256\" ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint(
                "ck_storage_object_encryption_mode",
                "\"encryption_mode\" IN ('SseKms', 'EnvelopeAesGcm')");
            table.HasCheckConstraint(
                "ck_storage_object_envelope_fields",
                "(\"encryption_mode\" = 'SseKms' AND \"nonce\" IS NULL AND \"tag\" IS NULL) OR " +
                "(\"encryption_mode\" = 'EnvelopeAesGcm' AND \"alg_version\" = 'AES-256-GCM:v1' AND " +
                "\"nonce\" IS NOT NULL AND \"tag\" IS NOT NULL AND " +
                "\"nonce\" ~ '^[A-Za-z0-9+/]{16}$' AND \"tag\" ~ '^[A-Za-z0-9+/]{22}==$')");
            table.HasCheckConstraint(
                "ck_storage_object_object_key",
                "\"object_key\" ~ ('^(?:[A-Za-z0-9][A-Za-z0-9_-]*/(?:[A-Za-z0-9_-]+/)*)?tenants/' || " +
                "\"tenant_id\"::text || '/objects/' || \"id\"::text || '$') " +
                "AND char_length(\"object_key\") <= 217");
            table.HasCheckConstraint(
                "ck_storage_object_object_version_id",
                "(\"object_version_id\" COLLATE \"C\") ~ '^[!-~]+$'");
            table.HasCheckConstraint(
                "ck_storage_object_etag",
                "(\"etag\" COLLATE \"C\") ~ '^[!#-~]+$'");
            table.HasCheckConstraint(
                "ck_storage_object_encryption_refs",
                "\"key_id\" <> '' AND \"alg_version\" <> ''");
        });

        builder.HasKey(storageObject => new { storageObject.TenantId, storageObject.Id });
        builder.Property(storageObject => storageObject.TenantId)
            .HasColumnName("tenant_id")
            .ValueGeneratedNever();
        builder.Property(storageObject => storageObject.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(storageObject => storageObject.StorageProfileId)
            .HasColumnName("storage_profile_id")
            .ValueGeneratedNever();
        builder.Property(storageObject => storageObject.Bucket)
            .HasColumnName("bucket")
            .HasMaxLength(63)
            .IsRequired();
        builder.Property(storageObject => storageObject.ObjectKey)
            .HasColumnName("object_key")
            .HasMaxLength(256)
            .IsRequired();
        builder.Property(storageObject => storageObject.ObjectVersionId)
            .HasColumnName("object_version_id")
            .HasMaxLength(1024)
            .IsRequired();
        builder.Property(storageObject => storageObject.ByteSize)
            .HasColumnName("byte_size")
            .IsRequired();
        builder.Property(storageObject => storageObject.Sha256)
            .HasColumnName("sha256")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(storageObject => storageObject.ETag)
            .HasColumnName("etag")
            .HasMaxLength(256)
            .IsRequired();
        builder.Property(storageObject => storageObject.EncryptionMode)
            .HasColumnName("encryption_mode")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(storageObject => storageObject.EncryptionKeyId)
            .HasColumnName("key_id")
            .HasMaxLength(512)
            .IsRequired();
        builder.Property(storageObject => storageObject.EncryptionAlgVersion)
            .HasColumnName("alg_version")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(storageObject => storageObject.Nonce)
            .HasColumnName("nonce")
            .HasMaxLength(256);
        builder.Property(storageObject => storageObject.Tag)
            .HasColumnName("tag")
            .HasMaxLength(256);
        builder.Property(storageObject => storageObject.CreatedAt)
            .HasColumnName("created_at")
            .IsRequired();
        builder.Ignore(storageObject => storageObject.ContentSha256Base64);

        builder.HasOne<StorageProfile>()
            .WithMany()
            .HasForeignKey(storageObject => new { storageObject.TenantId, storageObject.StorageProfileId })
            .HasPrincipalKey(profile => new { profile.TenantId, profile.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_storage_object_profile");

        builder.HasIndex(storageObject => new
        {
            storageObject.TenantId,
            storageObject.Bucket,
            storageObject.ObjectKey,
            storageObject.ObjectVersionId,
        })
            .IsUnique()
            .HasDatabaseName("ux_storage_object_tenant_bucket_key_version");
        builder.HasIndex(storageObject => new { storageObject.TenantId, storageObject.StorageProfileId })
            .HasDatabaseName("ix_storage_object_tenant_profile");
    }
}
