using CloudVNA.IngestionHost;
using CloudVNA.Modules.Ingestion.Application.Security;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.ConfigureHttpsDefaults(https => https.SslProtocols = TlsSecurityPolicy.AllowedProtocols);
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IGatewayCertificateDirectory>(new InMemoryGatewayCertificateDirectory());
builder.Services.AddSingleton(sp => new GatewayMtlsAuthenticator(
    sp.GetRequiredService<IGatewayCertificateDirectory>(),
    sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton(sp => new GatewayRateLimiter(
    GatewayRateLimitOptions.Default,
    sp.GetRequiredService<TimeProvider>()));

var app = builder.Build();
app.UseGatewayMtlsSecurity();
app.Run();
