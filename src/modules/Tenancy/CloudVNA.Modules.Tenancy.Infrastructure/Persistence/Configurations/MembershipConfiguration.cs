using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;

public sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable(
            "membership",
            "tenancy",
            table => table.HasCheckConstraint("ck_membership_status", "\"status\" IN ('Active', 'Disabled')"));
        builder.HasKey(membership => new { membership.TenantId, membership.Id });
        builder.Property(membership => membership.TenantId)
            .HasColumnName("tenant_id")
            .ValueGeneratedNever();
        builder.Property(membership => membership.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(membership => membership.UserId)
            .HasColumnName("user_id")
            .ValueGeneratedNever();
        builder.Property(membership => membership.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.HasIndex(membership => new { membership.TenantId, membership.UserId })
            .IsUnique()
            .HasFilter("\"status\" = 'Active'")
            .HasDatabaseName("ux_membership_tenant_user_active");
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(membership => membership.TenantId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_membership_tenant");
    }
}
