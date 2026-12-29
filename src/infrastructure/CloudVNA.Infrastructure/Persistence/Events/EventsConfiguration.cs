using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Infrastructure.Persistence.Events;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_message", "events", table =>
        {
            table.HasCheckConstraint(
                "ck_outbox_message_status",
                "\"status\" IN ('Pending', 'Dispatched', 'Failed', 'DeadLetter')");
            table.HasCheckConstraint("ck_outbox_message_attempt_count", "\"attempt_count\" >= 0");
            table.HasCheckConstraint(
                "ck_outbox_message_lease_pair",
                "(\"locked_by\" IS NULL) = (\"locked_until\" IS NULL)");
        });
        builder.HasKey(message => message.EventId);
        builder.Property(message => message.EventId)
            .HasColumnName("event_id").ValueGeneratedNever();
        builder.Property(message => message.TenantId)
            .HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(message => message.AggregateType)
            .HasColumnName("aggregate_type").HasMaxLength(128).IsRequired();
        builder.Property(message => message.AggregateId)
            .HasColumnName("aggregate_id").ValueGeneratedNever();
        builder.Property(message => message.EventType)
            .HasColumnName("event_type").HasMaxLength(200).IsRequired();
        builder.Property(message => message.SchemaVersion)
            .HasColumnName("schema_version").HasMaxLength(32).IsRequired();
        builder.Property(message => message.Payload)
            .HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        builder.Property(message => message.PayloadSha256)
            .HasColumnName("payload_sha256").HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(message => message.CorrelationId)
            .HasColumnName("correlation_id").ValueGeneratedNever();
        builder.Property(message => message.OccurredAt)
            .HasColumnName("occurred_at").IsRequired();
        builder.Property(message => message.AvailableAt)
            .HasColumnName("available_at").IsRequired();
        builder.Property(message => message.Status)
            .HasColumnName("status").HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(message => message.AttemptCount)
            .HasColumnName("attempt_count").HasDefaultValue(0).IsRequired();
        builder.Property(message => message.LockedBy)
            .HasColumnName("locked_by").HasMaxLength(128);
        builder.Property(message => message.LockedUntil)
            .HasColumnName("locked_until");
        builder.HasIndex(message => new { message.Status, message.AvailableAt })
            .HasDatabaseName("ix_outbox_message_status_available_at");
    }
}

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_message", "events");
        builder.HasKey(message => new { message.ConsumerName, message.EventId });
        builder.Property(message => message.ConsumerName)
            .HasColumnName("consumer_name").HasMaxLength(128).IsRequired();
        builder.Property(message => message.EventId)
            .HasColumnName("event_id").ValueGeneratedNever();
        builder.Property(message => message.TenantId)
            .HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(message => message.ProcessedAt)
            .HasColumnName("processed_at").IsRequired();
        builder.HasIndex(message => new { message.TenantId, message.ProcessedAt })
            .HasDatabaseName("ix_inbox_message_tenant_processed_at");
    }
}
