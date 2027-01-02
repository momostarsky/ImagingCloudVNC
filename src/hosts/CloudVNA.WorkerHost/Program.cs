using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using CloudVNA.Infrastructure.S3;
using CloudVNA.Infrastructure.Storage;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.Storage.Application.Orphans;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Application.Security;
using CloudVNA.WorkerHost;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration.GetValue<bool>("Storage:Gc:Enabled"))
{
    var connectionString = builder.Configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException("启用 Orphan GC 需要配置 ConnectionStrings:Postgres。");
    var keyBase64 = builder.Configuration["Storage:Credential:KeyBase64"]
        ?? throw new InvalidOperationException("启用 Orphan GC 需要配置 Storage:Credential:KeyBase64。");
    var keyId = builder.Configuration["Storage:Credential:KeyId"] ?? "local-kek://worker-gc";
    builder.Services.AddDbContext<CloudVnaDbContext>(options => options
        .UseNpgsql(connectionString, npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
        .AddInterceptors(new TenantRlsCommandInterceptor()));
    builder.Services.AddSingleton<ITenantContextAccessor, TenantContextAccessor>();
    builder.Services.AddSingleton<ICredentialKeyProvider>(_ => new StaticCredentialKeyProvider(keyBase64));
    builder.Services.AddSingleton<StorageCredentialProtector>();
    builder.Services.AddSingleton<IS3ProviderFactory, AmazonS3ProviderFactory>();
    builder.Services.AddScoped<StorageCredentialService>(services => new StorageCredentialService(
        services.GetRequiredService<CloudVnaDbContext>(),
        services.GetRequiredService<StorageCredentialProtector>(),
        keyId));
    builder.Services.AddScoped<IOrphanGcRunner, StorageOrphanGcService>();
    builder.Services.AddHostedService<OrphanGcBackgroundService>();
}

var app = builder.Build();
app.Run();
