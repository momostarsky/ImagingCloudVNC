using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Storage.Infrastructure.Persistence.Configurations;

public sealed class StorageCredentialConfiguration : IEntityTypeConfiguration<StorageCredential>
{
    public void Configure(EntityTypeBuilder<StorageCredential> builder)
    {
        builder.ToTable("storage_credential", "storage", table =>
        {
            table.HasCheckConstraint("ck_storage_credential_version", "\"version_no\" > 0");
            table.HasCheckConstraint(
                "ck_storage_credential_status",
                "\"status\" IN ('Active', 'Draining', 'Superseded', 'Revoked')");
            table.HasCheckConstraint(
                "ck_storage_credential_algorithm",
                "\"algorithm_version\" = 'AES-256-GCM:v1'");
            table.HasCheckConstraint(
                "ck_storage_credential_envelope",
                "\"key_id\" <> '' AND char_length(\"key_id\") <= 512 AND " +
                "\"nonce\" ~ '^[A-Za-z0-9+/]{16}$' AND " +
                "\"tag\" ~ '^[A-Za-z0-9+/]{22}==$' AND " +
                "\"ciphertext\" ~ '^[A-Za-z0-9+/]+={0,2}$' AND char_length(\"ciphertext\") <= 16384");
            table.HasCheckConstraint(
                "ck_storage_credential_overlap",
                "(\"status\" = 'Draining' AND \"overlap_until\" IS NOT NULL) OR " +
                "(\"status\" <> 'Draining' AND \"overlap_until\" IS NULL)");
            table.HasCheckConstraint(
                "ck_storage_credential_retired",
                "(\"status\" IN ('Superseded', 'Revoked') AND \"retired_at\" IS NOT NULL) OR " +
                "(\"status\" IN ('Active', 'Draining') AND \"retired_at\" IS NULL)");
        });

        builder.HasKey(credential => new { credential.TenantId, credential.Id });
        builder.Property(credential => credential.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(credential => credential.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(credential => credential.StorageProfileId)
            .HasColumnName("storage_profile_id").ValueGeneratedNever();
        builder.Property(credential => credential.VersionNo).HasColumnName("version_no").IsRequired();
        builder.Property(credential => credential.Status)
            .HasColumnName("status").HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(credential => credential.KeyId).HasColumnName("key_id").HasMaxLength(512).IsRequired();
        builder.Property(credential => credential.StoredAlgorithmVersion)
            .HasColumnName("algorithm_version").HasMaxLength(64).IsRequired();
        builder.Property(credential => credential.Nonce).HasColumnName("nonce").HasMaxLength(64).IsRequired();
        builder.Property(credential => credential.Ciphertext)
            .HasColumnName("ciphertext").HasMaxLength(16384).IsRequired();
        builder.Property(credential => credential.Tag).HasColumnName("tag").HasMaxLength(64).IsRequired();
        builder.Property(credential => credential.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(credential => credential.ActivatedAt).HasColumnName("activated_at");
        builder.Property(credential => credential.RetiredAt).HasColumnName("retired_at");
        builder.Property(credential => credential.OverlapUntil).HasColumnName("overlap_until");

        builder.HasOne<StorageProfile>()
            .WithMany()
            .HasForeignKey(credential => new { credential.TenantId, credential.StorageProfileId })
            .HasPrincipalKey(profile => new { profile.TenantId, profile.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_storage_credential_profile");

        builder.HasIndex(credential => new
        {
            credential.TenantId,
            credential.StorageProfileId,
            credential.VersionNo,
        })
            .IsUnique()
            .HasDatabaseName("ux_storage_credential_profile_version");
        builder.HasIndex(credential => new { credential.TenantId, credential.StorageProfileId })
            .IsUnique()
            .HasFilter("\"status\" = 'Active'")
            .HasDatabaseName("ux_storage_credential_profile_active");
        builder.HasIndex(credential => new { credential.TenantId, credential.StorageProfileId, credential.Status })
            .HasDatabaseName("ix_storage_credential_profile_status");
    }
}
