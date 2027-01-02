using CloudVNA.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Identity.Infrastructure.Persistence.Configurations;

public sealed class CertificateRecoveryRequestConfiguration : IEntityTypeConfiguration<CertificateRecoveryRequest>
{
    public void Configure(EntityTypeBuilder<CertificateRecoveryRequest> builder)
    {
        builder.ToTable(
            "certificate_recovery_request",
            "identity",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_certificate_recovery_request_status",
                    "\"status\" IN ('Pending','Approved','Rejected')");
                table.HasCheckConstraint(
                    "ck_certificate_recovery_request_reason",
                    "char_length(btrim(\"reason\")) BETWEEN 1 AND 256");
            });
        builder.HasKey(request => new { request.TenantId, request.Id });
        builder.Property(request => request.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(request => request.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(request => request.GatewayId).HasColumnName("gateway_id").ValueGeneratedNever();
        builder.Property(request => request.CredentialId).HasColumnName("credential_id").ValueGeneratedNever();
        builder.Property(request => request.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(request => request.Reason).HasColumnName("reason").HasMaxLength(256).IsRequired();
        builder.Property(request => request.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property(request => request.RequestedAt).HasColumnName("requested_at").IsRequired();
        builder.Property(request => request.ApprovedBy).HasColumnName("approved_by");
        builder.Property(request => request.ApprovedAt).HasColumnName("approved_at");
        builder.Property(request => request.IssuedCredentialId).HasColumnName("issued_credential_id");
        builder.Property(request => request.DecisionReason).HasColumnName("decision_reason").HasMaxLength(256);
        builder.HasIndex(request => new { request.TenantId, request.CredentialId, request.Status })
            .HasDatabaseName("ix_certificate_recovery_request_tenant_credential_status");
        builder.HasIndex(request => new { request.TenantId, request.GatewayId })
            .HasDatabaseName("ix_certificate_recovery_request_tenant_gateway");
    }
}
