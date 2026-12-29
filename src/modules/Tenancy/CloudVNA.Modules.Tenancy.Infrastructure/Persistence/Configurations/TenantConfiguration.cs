using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;

public sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable(
            "tenant",
            "tenancy",
            table => table.HasCheckConstraint("ck_tenant_status", "\"status\" IN ('Active', 'Disabled')"));
        builder.HasKey(tenant => tenant.Id);
        builder.Property(tenant => tenant.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(tenant => tenant.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(tenant => tenant.Country)
            .HasColumnName("country")
            .HasMaxLength(2)
            .IsRequired();
        builder.Property(tenant => tenant.TimeZone)
            .HasColumnName("time_zone")
            .HasMaxLength(64)
            .IsRequired();
    }
}
