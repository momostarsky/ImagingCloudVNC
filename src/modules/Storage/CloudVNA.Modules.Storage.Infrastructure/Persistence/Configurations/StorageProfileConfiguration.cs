using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Storage.Infrastructure.Persistence.Configurations;

public sealed class StorageProfileConfiguration : IEntityTypeConfiguration<StorageProfile>
{
    public void Configure(EntityTypeBuilder<StorageProfile> builder)
    {
        builder.ToTable("storage_profile", "storage", table =>
        {
            table.HasCheckConstraint("ck_storage_profile_provider_v1", "\"provider_type\" = 'S3'");
            table.HasCheckConstraint(
                "ck_storage_profile_encryption",
                "\"encryption_mode\" IN ('SseKms', 'EnvelopeAesGcm')");
            table.HasCheckConstraint(
                "ck_storage_profile_lifecycle",
                "\"lifecycle_class\" IN ('Standard', 'InfrequentAccess', 'Archive')");
            table.HasCheckConstraint("ck_storage_profile_status", "\"status\" IN ('Active', 'Disabled')");
            table.HasCheckConstraint(
                "ck_storage_profile_active_flags",
                "\"status\" <> 'Active' OR \"read_enabled\" OR \"write_enabled\"");
            table.HasCheckConstraint(
                "ck_storage_profile_default_flags",
                "NOT \"default_for_new_objects\" OR (\"status\" = 'Active' AND \"write_enabled\")");
            table.HasCheckConstraint(
                "ck_storage_profile_capacity",
                "\"capacity_limit_bytes\" IS NULL OR \"capacity_limit_bytes\" > 0");
            table.HasCheckConstraint(
                "ck_storage_profile_object_limit",
                "\"object_count_limit\" IS NULL OR \"object_count_limit\" > 0");
        });

        builder.HasKey(profile => new { profile.TenantId, profile.Id });
        builder.Property(profile => profile.TenantId)
            .HasColumnName("tenant_id")
            .ValueGeneratedNever();
        builder.Property(profile => profile.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(profile => profile.Name)
            .HasColumnName("name")
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(profile => profile.ProviderType)
            .HasColumnName("provider_type")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(profile => profile.Endpoint)
            .HasColumnName("endpoint")
            .HasMaxLength(2048)
            .IsRequired();
        builder.Property(profile => profile.Region)
            .HasColumnName("region")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(profile => profile.BucketName)
            .HasColumnName("bucket_name")
            .HasMaxLength(63)
            .IsRequired();
        builder.Property(profile => profile.KeyPrefix)
            .HasColumnName("key_prefix")
            .HasMaxLength(128)
            .HasDefaultValue(string.Empty)
            .IsRequired();
        builder.Property(profile => profile.CredentialSecretRef)
            .HasColumnName("credential_secret_ref")
            .HasMaxLength(512)
            .IsRequired();
        builder.Property(profile => profile.EncryptionMode)
            .HasColumnName("encryption_mode")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(profile => profile.EncryptionKeyRef)
            .HasColumnName("encryption_key_ref")
            .HasMaxLength(512)
            .IsRequired();
        builder.Property(profile => profile.DefaultForNewObjects)
            .HasColumnName("default_for_new_objects")
            .HasDefaultValue(false)
            .IsRequired();
        builder.Property(profile => profile.ReadEnabled)
            .HasColumnName("read_enabled")
            .HasDefaultValue(true)
            .IsRequired();
        builder.Property(profile => profile.WriteEnabled)
            .HasColumnName("write_enabled")
            .HasDefaultValue(true)
            .IsRequired();
        builder.Property(profile => profile.LifecycleClass)
            .HasColumnName("lifecycle_class")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(profile => profile.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .HasDefaultValue(StorageProfileStatus.Active)
            .IsRequired();
        builder.Property(profile => profile.CapacityLimitBytes)
            .HasColumnName("capacity_limit_bytes");
        builder.Property(profile => profile.ObjectCountLimit)
            .HasColumnName("object_count_limit");

        builder.HasIndex(profile => new { profile.TenantId, profile.Name })
            .IsUnique()
            .HasDatabaseName("ux_storage_profile_tenant_name");
        builder.HasIndex(profile => profile.TenantId)
            .IsUnique()
            .HasFilter("\"default_for_new_objects\" AND \"status\" = 'Active'")
            .HasDatabaseName("ux_storage_profile_tenant_default_active");
        builder.HasIndex(profile => new { profile.TenantId, profile.Status })
            .HasDatabaseName("ix_storage_profile_tenant_status");
    }
}
