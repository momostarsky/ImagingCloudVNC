using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Infrastructure.Persistence.Audit;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_log", "audit", table =>
        {
            table.HasCheckConstraint("ck_audit_log_sequence_no", "\"sequence_no\" > 0");
            table.HasCheckConstraint("ck_audit_log_outcome", "\"outcome\" IN ('Success', 'Denied', 'Failure')");
            table.HasCheckConstraint(
                "ck_audit_log_hashes",
                "\"previous_hash\" ~ '^[0-9a-f]{64}$' AND \"entry_hash\" ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint("ck_audit_log_metadata_object", "json_typeof(\"metadata\") = 'object'");
        });
        builder.HasKey(x => x.AuditId);
        builder.Property(x => x.AuditId).HasColumnName("audit_id").ValueGeneratedNever();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(x => x.SequenceNo).HasColumnName("sequence_no").IsRequired();
        builder.Property(x => x.OccurredAt).HasColumnName("occurred_at").IsRequired();
        builder.Property(x => x.PrincipalType).HasColumnName("principal_type").HasMaxLength(64).IsRequired();
        builder.Property(x => x.PrincipalId).HasColumnName("principal_id");
        builder.Property(x => x.CredentialFingerprint).HasColumnName("credential_fingerprint").HasMaxLength(128);
        builder.Property(x => x.Action).HasColumnName("action").HasMaxLength(128).IsRequired();
        builder.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(128);
        builder.Property(x => x.TargetId).HasColumnName("target_id").HasMaxLength(256);
        builder.Property(x => x.Outcome).HasColumnName("outcome").HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ReasonCode).HasColumnName("reason_code").HasMaxLength(128);
        builder.Property(x => x.IpHash).HasColumnName("ip_hash").HasMaxLength(128);
        builder.Property(x => x.CorrelationId).HasColumnName("correlation_id").ValueGeneratedNever();
        builder.Property(x => x.MetadataJson).HasColumnName("metadata").HasColumnType("json").IsRequired();
        builder.Property(x => x.PreviousHash).HasColumnName("previous_hash").HasMaxLength(64).IsRequired();
        builder.Property(x => x.EntryHash).HasColumnName("entry_hash").HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.TenantId, x.SequenceNo })
            .IsUnique().HasDatabaseName("ux_audit_log_tenant_sequence_no");
        builder.HasIndex(x => new { x.TenantId, x.OccurredAt }).HasDatabaseName("ix_audit_log_tenant_occurred_at");
        builder.HasIndex(x => new { x.TenantId, x.PrincipalType, x.PrincipalId, x.OccurredAt })
            .HasDatabaseName("ix_audit_log_principal_occurred_at");
        builder.HasIndex(x => new { x.TenantId, x.Action }).HasDatabaseName("ix_audit_log_tenant_action");
    }
}
