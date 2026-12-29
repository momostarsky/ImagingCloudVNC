using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CloudVNA.Infrastructure.Persistence;

public sealed class CloudVnaDbContextFactory : IDesignTimeDbContextFactory<CloudVnaDbContext>
{
    private const string DefaultDesignTimeConnectionString =
        "Host=localhost;Port=5432;Database=cloudvna_design;Username=cvna_migrator";

    public CloudVnaDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("CLOUDVNA_DESIGN_CONNECTION")
            ?? DefaultDesignTimeConnectionString;

        var optionsBuilder = new DbContextOptionsBuilder<CloudVnaDbContext>();
        optionsBuilder.UseNpgsql(
            connectionString,
            npgsql => npgsql
                .SetPostgresVersion(new Version(16, 0))
                .MigrationsAssembly(typeof(CloudVnaDbContext).Assembly.GetName().Name));

        return new CloudVnaDbContext(optionsBuilder.Options);
    }
}
