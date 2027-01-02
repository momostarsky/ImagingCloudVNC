using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;

public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable(
            "role",
            "tenancy",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_role_code",
                    "\"code\" ~ '^[A-Za-z0-9_]{1,64}$'");
            });
        builder.HasKey(role => new { role.TenantId, role.Id });
        builder.Property(role => role.TenantId)
            .HasColumnName("tenant_id")
            .ValueGeneratedNever();
        builder.Property(role => role.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(role => role.Code)
            .HasColumnName("code")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(role => role.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(role => role.IsSystem)
            .HasColumnName("is_system")
            .IsRequired();
        builder.HasIndex(role => new { role.TenantId, role.Code })
            .IsUnique()
            .HasDatabaseName("ux_role_tenant_code");
        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(role => role.TenantId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_role_tenant");
    }
}
