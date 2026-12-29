using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;

public sealed class RoleAssignmentConfiguration : IEntityTypeConfiguration<RoleAssignment>
{
    public void Configure(EntityTypeBuilder<RoleAssignment> builder)
    {
        builder.ToTable("role_assignment", "tenancy");
        builder.HasKey(assignment => new { assignment.TenantId, assignment.Id });
        builder.Property(assignment => assignment.TenantId)
            .HasColumnName("tenant_id")
            .ValueGeneratedNever();
        builder.Property(assignment => assignment.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(assignment => assignment.MembershipId)
            .HasColumnName("membership_id")
            .ValueGeneratedNever();
        builder.Property(assignment => assignment.RoleCode)
            .HasColumnName("role_code")
            .HasMaxLength(64)
            .IsRequired();
        builder.HasIndex(assignment => new { assignment.TenantId, assignment.MembershipId, assignment.RoleCode })
            .IsUnique()
            .HasDatabaseName("ux_role_assignment_tenant_membership_role");
        builder.HasOne<Membership>()
            .WithMany()
            .HasForeignKey(assignment => new { assignment.TenantId, assignment.MembershipId })
            .HasPrincipalKey(membership => new { membership.TenantId, membership.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_role_assignment_membership");
    }
}
