using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;

public sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable(
            "role_permission",
            "tenancy",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_role_permission_code",
                    "\"permission_code\" ~ '^[A-Za-z0-9._-]{1,128}$'");
            });
        builder.HasKey(permission => new { permission.TenantId, permission.Id });
        builder.Property(permission => permission.TenantId)
            .HasColumnName("tenant_id")
            .ValueGeneratedNever();
        builder.Property(permission => permission.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(permission => permission.RoleId)
            .HasColumnName("role_id")
            .ValueGeneratedNever();
        builder.Property(permission => permission.PermissionCode)
            .HasColumnName("permission_code")
            .HasMaxLength(128)
            .IsRequired();
        builder.HasIndex(permission => new { permission.TenantId, permission.RoleId, permission.PermissionCode })
            .IsUnique()
            .HasDatabaseName("ux_role_permission_tenant_role_code");
        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(permission => new { permission.TenantId, permission.RoleId })
            .HasPrincipalKey(role => new { role.TenantId, role.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_role_permission_role");
    }
}
