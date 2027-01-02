using CloudVNA.Modules.Gateways.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CloudVNA.Modules.Gateways.Infrastructure.Persistence.Configurations;

public sealed class GatewayConfiguration : IEntityTypeConfiguration<Gateway>
{
    public void Configure(EntityTypeBuilder<Gateway> builder)
    {
        builder.ToTable(
            "gateway",
            "gateways",
            table =>
            {
                table.HasCheckConstraint("ck_gateway_status", "\"status\" IN ('Active','Suspended')");
                table.HasCheckConstraint("ck_gateway_name", "char_length(btrim(\"name\")) BETWEEN 1 AND 128");
            });
        builder.HasKey(gateway => new { gateway.TenantId, gateway.Id });
        builder.Property(gateway => gateway.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(gateway => gateway.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(gateway => gateway.Name).HasColumnName("name").HasMaxLength(128).IsRequired();
        builder.Property(gateway => gateway.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(gateway => gateway.RegisteredAt).HasColumnName("registered_at").IsRequired();
        builder.Property(gateway => gateway.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.HasIndex(gateway => new { gateway.TenantId, gateway.Name })
            .IsUnique()
            .HasDatabaseName("ux_gateway_tenant_name");
    }
}

public sealed class CallingAeBindingConfiguration : IEntityTypeConfiguration<CallingAeBinding>
{
    public void Configure(EntityTypeBuilder<CallingAeBinding> builder)
    {
        builder.ToTable(
            "calling_ae_binding",
            "gateways",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_calling_ae_binding_title",
                    "\"calling_ae_title\" ~ '^[A-Z0-9_ -]{1,16}$'");
            });
        builder.HasKey(binding => new { binding.TenantId, binding.Id });
        builder.Property(binding => binding.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(binding => binding.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(binding => binding.GatewayId).HasColumnName("gateway_id").ValueGeneratedNever();
        builder.Property(binding => binding.CallingAeTitle).HasColumnName("calling_ae_title").HasMaxLength(16).IsRequired();
        builder.Property(binding => binding.BoundAt).HasColumnName("bound_at").IsRequired();
        builder.HasIndex(binding => new { binding.TenantId, binding.CallingAeTitle })
            .IsUnique()
            .HasDatabaseName("ux_calling_ae_binding_tenant_title");
        builder.HasIndex(binding => new { binding.TenantId, binding.GatewayId })
            .HasDatabaseName("ix_calling_ae_binding_tenant_gateway");
        builder.HasOne<Gateway>()
            .WithMany()
            .HasForeignKey(binding => new { binding.TenantId, binding.GatewayId })
            .HasPrincipalKey(gateway => new { gateway.TenantId, gateway.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_calling_ae_binding_gateway");
    }
}

public sealed class GatewayCallbackProfileConfiguration : IEntityTypeConfiguration<GatewayCallbackProfile>
{
    public void Configure(EntityTypeBuilder<GatewayCallbackProfile> builder)
    {
        builder.ToTable(
            "gateway_callback_profile",
            "gateways",
            table =>
            {
                table.HasCheckConstraint(
                    "ck_gateway_callback_profile_title",
                    "\"callback_ae_title\" ~ '^[A-Z0-9_ -]{1,16}$'");
                table.HasCheckConstraint(
                    "ck_gateway_callback_profile_port",
                    "\"port\" BETWEEN 1 AND 65535");
                table.HasCheckConstraint(
                    "ck_gateway_callback_profile_fingerprint",
                    "\"tls_fingerprint_sha256\" ~ '^[0-9a-f]{64}$'");
                table.HasCheckConstraint(
                    "ck_gateway_callback_profile_concurrency",
                    "\"max_concurrency\" BETWEEN 1 AND 1024");
            });
        builder.HasKey(profile => new { profile.TenantId, profile.Id });
        builder.Property(profile => profile.TenantId).HasColumnName("tenant_id").ValueGeneratedNever();
        builder.Property(profile => profile.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(profile => profile.GatewayId).HasColumnName("gateway_id").ValueGeneratedNever();
        builder.Property(profile => profile.CallbackAeTitle).HasColumnName("callback_ae_title").HasMaxLength(16).IsRequired();
        builder.Property(profile => profile.Host).HasColumnName("host").HasMaxLength(253).IsRequired();
        builder.Property(profile => profile.Port).HasColumnName("port").IsRequired();
        builder.Property(profile => profile.TlsFingerprintSha256).HasColumnName("tls_fingerprint_sha256").HasMaxLength(64).IsRequired();
        builder.Property(profile => profile.MaxConcurrency).HasColumnName("max_concurrency").IsRequired();
        builder.Property(profile => profile.RegisteredAt).HasColumnName("registered_at").IsRequired();
        builder.HasIndex(profile => new { profile.TenantId, profile.GatewayId })
            .IsUnique()
            .HasDatabaseName("ux_gateway_callback_profile_tenant_gateway");
        builder.HasOne<Gateway>()
            .WithMany()
            .HasForeignKey(profile => new { profile.TenantId, profile.GatewayId })
            .HasPrincipalKey(gateway => new { gateway.TenantId, gateway.Id })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_gateway_callback_profile_gateway");
    }
}
