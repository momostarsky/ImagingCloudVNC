using CloudVNA.Infrastructure.Admin;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? "Host=localhost;Database=cloudvna;Username=cvna_app";
builder.Services.AddDbContext<CloudVnaDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddSingleton<ITenantContextAccessor, TenantContextAccessor>();
builder.Services.AddScoped<IAdminPortalQuery, AdminPortalService>();
builder.Services.AddRazorPages();

var app = builder.Build();
app.MapRazorPages();
app.Run();
