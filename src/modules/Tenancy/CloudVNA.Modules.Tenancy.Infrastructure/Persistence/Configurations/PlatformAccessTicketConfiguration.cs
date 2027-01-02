using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;

public sealed class PlatformAccessTicketConfiguration : IEntityTypeConfiguration<PlatformAccessTicket>
{
    public void Configure(EntityTypeBuilder<PlatformAccessTicket> builder)
    {
        builder.ToTable(
            "platform_access_ticket",
            "tenancy",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_platform_access_ticket_status",
                    "\"status\" IN ('Pending','Approved','Rejected','Revoked','Expired')");
                table.HasCheckConstraint(
                    "ck_platform_access_ticket_reason",
                    "char_length(btrim(\"reason_code\")) BETWEEN 1 AND 128");
                table.HasCheckConstraint(
                    "ck_platform_access_ticket_permissions",
                    "cardinality(\"permissions\") > 0");
                table.HasCheckConstraint(
                    "ck_platform_access_ticket_no_self_approval",
                    "\"approved_by\" IS NULL OR \"approved_by\" <> \"requested_by\"");
            });
        builder.HasKey(ticket => new { ticket.TenantId, ticket.Id });
        builder.Property(ticket => ticket.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(ticket => ticket.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(ticket => ticket.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(ticket => ticket.RequestedBy).HasColumnName("requested_by").IsRequired();
        builder.Property(ticket => ticket.RequestedAt).HasColumnName("requested_at").IsRequired();
        builder.Property(ticket => ticket.ReasonCode).HasColumnName("reason_code").HasMaxLength(128).IsRequired();
        builder.Property(ticket => ticket.Permissions).HasColumnName("permissions").HasColumnType("text[]").IsRequired();
        builder.Property(ticket => ticket.ExpiresAt).HasColumnName("expires_at").IsRequired();
        builder.Property(ticket => ticket.ApprovedBy).HasColumnName("approved_by");
        builder.Property(ticket => ticket.ApprovedAt).HasColumnName("approved_at");
        builder.Property(ticket => ticket.RejectedBy).HasColumnName("rejected_by");
        builder.Property(ticket => ticket.RejectedAt).HasColumnName("rejected_at");
        builder.Property(ticket => ticket.RevokedBy).HasColumnName("revoked_by");
        builder.Property(ticket => ticket.RevokedAt).HasColumnName("revoked_at");
        builder.Property(ticket => ticket.DecisionReason).HasColumnName("decision_reason").HasMaxLength(256);
        builder.HasIndex(ticket => new { ticket.TenantId, ticket.Status, ticket.ExpiresAt })
            .HasDatabaseName("ix_platform_access_ticket_tenant_status_expires");
        builder.HasIndex(ticket => new { ticket.TenantId, ticket.RequestedBy })
            .HasDatabaseName("ix_platform_access_ticket_tenant_requester");
    }
}
