using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Storage.Infrastructure.Persistence.Configurations;

public sealed class StorageQuotaReservationConfiguration : IEntityTypeConfiguration<StorageQuotaReservation>
{
    public void Configure(EntityTypeBuilder<StorageQuotaReservation> builder)
    {
        builder.ToTable("storage_quota_reservation", "storage", table =>
        {
            table.HasCheckConstraint("ck_storage_quota_requested_positive", "\"requested_bytes\" > 0");
            table.HasCheckConstraint(
                "ck_storage_quota_status",
                "\"status\" IN ('Reserved', 'Confirmed', 'Released', 'Expired')");
            table.HasCheckConstraint(
                "ck_storage_quota_confirmed",
                "\"confirmed_bytes\" IS NULL OR (\"confirmed_bytes\" > 0 AND \"confirmed_bytes\" <= \"requested_bytes\")");
            table.HasCheckConstraint(
                "ck_storage_quota_status_fields",
                "(\"status\" = 'Confirmed' AND \"confirmed_bytes\" IS NOT NULL AND \"confirmed_at\" IS NOT NULL) OR " +
                "(\"status\" <> 'Confirmed' AND \"confirmed_bytes\" IS NULL AND \"confirmed_at\" IS NULL)");
            table.HasCheckConstraint(
                "ck_storage_quota_released",
                "(\"status\" = 'Released' AND \"released_at\" IS NOT NULL) OR " +
                "(\"status\" <> 'Released' AND \"released_at\" IS NULL)");
            table.HasCheckConstraint(
                "ck_storage_quota_key",
                "\"reservation_key\" ~ '^[A-Za-z0-9][A-Za-z0-9:_-]{0,127}$'");
            table.HasCheckConstraint("ck_storage_quota_expiry", "\"expires_at\" > \"created_at\"");
        });

        builder.HasKey(reservation => new { reservation.TenantId, reservation.Id });
        builder.Property(reservation => reservation.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(reservation => reservation.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(reservation => reservation.StorageProfileId)
            .HasColumnName("storage_profile_id").ValueGeneratedNever();
        builder.Property(reservation => reservation.ReservationKey)
            .HasColumnName("reservation_key").HasMaxLength(128).IsRequired();
        builder.Property(reservation => reservation.RequestedBytes)
            .HasColumnName("requested_bytes").IsRequired();
        builder.Property(reservation => reservation.ConfirmedBytes).HasColumnName("confirmed_bytes");
        builder.Property(reservation => reservation.Status)
            .HasColumnName("status").HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(reservation => reservation.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(reservation => reservation.ExpiresAt).HasColumnName("expires_at").IsRequired();
        builder.Property(reservation => reservation.ConfirmedAt).HasColumnName("confirmed_at");
        builder.Property(reservation => reservation.ReleasedAt).HasColumnName("released_at");

        builder.HasOne<StorageProfile>()
            .WithMany()
            .HasForeignKey(reservation => new { reservation.TenantId, reservation.StorageProfileId })
            .HasPrincipalKey(profile => new { profile.TenantId, profile.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_storage_quota_reservation_profile");

        builder.HasIndex(reservation => new { reservation.TenantId, reservation.ReservationKey })
            .IsUnique()
            .HasDatabaseName("ux_storage_quota_reservation_tenant_key");
        builder.HasIndex(reservation => new { reservation.TenantId, reservation.StorageProfileId, reservation.Status })
            .HasDatabaseName("ix_storage_quota_reservation_profile_status");
    }
}
