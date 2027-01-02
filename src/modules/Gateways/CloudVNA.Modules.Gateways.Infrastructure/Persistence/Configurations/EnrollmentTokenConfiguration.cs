using CloudVNA.Modules.Gateways.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Gateways.Infrastructure.Persistence.Configurations;

public sealed class EnrollmentTokenConfiguration : IEntityTypeConfiguration<EnrollmentToken>
{
    public void Configure(EntityTypeBuilder<EnrollmentToken> builder)
    {
        builder.ToTable(
            "enrollment_token",
            "gateways",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_enrollment_token_hash",
                    "\"token_hash\" ~ '^[0-9a-f]{64}$'");
                table.HasCheckConstraint(
                    "ck_enrollment_token_expires",
                    "\"expires_at\" > \"created_at\"");
                table.HasCheckConstraint(
                    "ck_enrollment_token_purpose",
                    "char_length(\"purpose\") BETWEEN 1 AND 32");
            });
        builder.HasKey(token => new { token.TenantId, token.Id });
        builder.Property(token => token.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(token => token.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(token => token.GatewayId).HasColumnName("gateway_id").ValueGeneratedNever();
        builder.Property(token => token.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
        builder.Property(token => token.Purpose).HasColumnName("purpose").HasMaxLength(32).IsRequired();
        builder.Property(token => token.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(token => token.ExpiresAt).HasColumnName("expires_at").IsRequired();
        builder.Property(token => token.ConsumedAt).HasColumnName("consumed_at");
        builder.Property(token => token.RevokedAt).HasColumnName("revoked_at");
        builder.Ignore(token => token.IsConsumed);
        builder.Ignore(token => token.IsRevoked);
        builder.HasIndex(token => new { token.TenantId, token.TokenHash })
            .IsUnique()
            .HasDatabaseName("ux_enrollment_token_tenant_hash");
        builder.HasIndex(token => new { token.TenantId, token.GatewayId })
            .HasDatabaseName("ix_enrollment_token_tenant_gateway");
        builder.HasOne<Gateway>()
            .WithMany()
            .HasForeignKey(token => new { token.TenantId, token.GatewayId })
            .HasPrincipalKey(gateway => new { gateway.TenantId, gateway.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_enrollment_token_gateway");
    }
}
