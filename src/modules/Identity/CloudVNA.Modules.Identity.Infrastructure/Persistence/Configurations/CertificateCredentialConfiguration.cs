using CloudVNA.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Identity.Infrastructure.Persistence.Configurations;

public sealed class CertificateCredentialConfiguration : IEntityTypeConfiguration<CertificateCredential>
{
    public void Configure(EntityTypeBuilder<CertificateCredential> builder)
    {
        builder.ToTable(
            "certificate_credential",
            "identity",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_certificate_credential_status",
                    "\"status\" IN ('PendingActivation','Active','Revoked','Expired','Superseded')");
                table.HasCheckConstraint(
                    "ck_certificate_credential_der_sha256",
                    "\"der_sha256\" ~ '^[0-9a-f]{64}$'");
                table.HasCheckConstraint(
                    "ck_certificate_credential_validity",
                    "\"not_after\" > \"not_before\"");
                table.HasCheckConstraint(
                    "ck_certificate_credential_serial",
                    "char_length(\"serial_number\") BETWEEN 1 AND 64");
            });
        builder.HasKey(credential => new { credential.TenantId, credential.Id });
        builder.Property(credential => credential.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(credential => credential.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(credential => credential.GatewayId).HasColumnName("gateway_id").ValueGeneratedNever();
        builder.Property(credential => credential.CertificateDer).HasColumnName("certificate_der").IsRequired();
        builder.Property(credential => credential.DerSha256).HasColumnName("der_sha256").HasMaxLength(64).IsRequired();
        builder.Property(credential => credential.SerialNumber).HasColumnName("serial_number").HasMaxLength(64).IsRequired();
        builder.Property(credential => credential.IssuerDn).HasColumnName("issuer_dn").HasMaxLength(512).IsRequired();
        builder.Property(credential => credential.SubjectDn).HasColumnName("subject_dn").HasMaxLength(512).IsRequired();
        builder.Property(credential => credential.NotBefore).HasColumnName("not_before").IsRequired();
        builder.Property(credential => credential.NotAfter).HasColumnName("not_after").IsRequired();
        builder.Property(credential => credential.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(credential => credential.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(credential => credential.ActivatedAt).HasColumnName("activated_at");
        builder.Property(credential => credential.RevokedAt).HasColumnName("revoked_at");
        builder.Property(credential => credential.RevocationReason).HasColumnName("revocation_reason").HasMaxLength(128);
        builder.Property(credential => credential.SupersedesCredentialId).HasColumnName("supersedes_credential_id");
        builder.Property(credential => credential.OverlapUntil).HasColumnName("overlap_until");
        builder.HasIndex(credential => new { credential.TenantId, credential.DerSha256 })
            .IsUnique()
            .HasDatabaseName("ux_certificate_credential_tenant_der_sha256");
        builder.HasIndex(credential => new { credential.TenantId, credential.SerialNumber })
            .IsUnique()
            .HasDatabaseName("ux_certificate_credential_tenant_serial");
        builder.HasIndex(credential => new { credential.TenantId, credential.GatewayId, credential.Status })
            .HasDatabaseName("ix_certificate_credential_tenant_gateway_status");
    }
}
