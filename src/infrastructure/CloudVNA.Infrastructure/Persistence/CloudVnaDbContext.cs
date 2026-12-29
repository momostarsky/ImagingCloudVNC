using System.Reflection;
using CloudVNA.Modules.Tenancy.Domain;
using CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Persistence;

public sealed class CloudVnaDbContext : DbContext
{
    private static readonly Assembly[] ModuleConfigurationAssemblies =
    [
        typeof(TenantConfiguration).Assembly,
    ];

    public CloudVnaDbContext(DbContextOptions<CloudVnaDbContext> options) : base(options)
    {
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.OnModelCreating(modelBuilder);

        foreach (var assembly in ModuleConfigurationAssemblies)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }
    }
}
