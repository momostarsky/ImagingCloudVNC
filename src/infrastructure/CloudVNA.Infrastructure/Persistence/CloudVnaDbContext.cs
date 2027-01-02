using System.Reflection;
using CloudVNA.Infrastructure.Persistence.Audit;
using CloudVNA.Infrastructure.Persistence.Events;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;
using CloudVNA.Modules.Storage.Domain;
using CloudVNA.Modules.Storage.Infrastructure.Persistence.Configurations;
using CloudVNA.Modules.Tenancy.Infrastructure.Persistence.Configurations;
using CloudVNA.Modules.Gateways.Domain;
using CloudVNA.Modules.Gateways.Infrastructure.Persistence.Configurations;
using CloudVNA.Modules.Identity.Domain;
using CloudVNA.Modules.Identity.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Persistence;

public sealed class CloudVnaDbContext : DbContext
{
    private static readonly Assembly[] ModuleConfigurationAssemblies =
    [
        typeof(TenantConfiguration).Assembly,
        typeof(StorageProfileConfiguration).Assembly,
        typeof(GatewayConfiguration).Assembly,
        typeof(CertificateCredentialConfiguration).Assembly,
        typeof(CloudVnaDbContext).Assembly,
    ];

    private readonly ITenantContextAccessor? _tenantContextAccessor;
    private Guid? _sessionTenantId;

    public CloudVnaDbContext(
        DbContextOptions<CloudVnaDbContext> options,
        ITenantContextAccessor? tenantContextAccessor = null) : base(options)
    {
        _tenantContextAccessor = tenantContextAccessor;
    }

    /// <summary>查询过滤器使用的当前租户；缺失时为 Guid.Empty（无数据可见），不得回退默认租户。</summary>
    public Guid CurrentTenantId =>
        _tenantContextAccessor?.Current?.TenantId ?? _sessionTenantId ?? Guid.Empty;

    public ITenantContext? CurrentTenantContext => _tenantContextAccessor?.Current;

    public Guid RequireTenantId()
    {
        var tenantId = CurrentTenantId;
        return tenantId == Guid.Empty
            ? throw new TenantContextMissingException()
            : tenantId;
    }

    internal void ApplySessionTenant(Guid tenantId)
    {
        if (tenantId == Guid.Empty) throw new TenantContextMissingException();
        _sessionTenantId = tenantId;
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<PlatformAccessTicket> PlatformAccessTickets => Set<PlatformAccessTicket>();

    public DbSet<Gateway> Gateways => Set<Gateway>();

    public DbSet<CallingAeBinding> CallingAeBindings => Set<CallingAeBinding>();

    public DbSet<GatewayCallbackProfile> GatewayCallbackProfiles => Set<GatewayCallbackProfile>();

    public DbSet<EnrollmentToken> EnrollmentTokens => Set<EnrollmentToken>();

    public DbSet<CertificateCredential> CertificateCredentials => Set<CertificateCredential>();

    public DbSet<CertificateRecoveryRequest> CertificateRecoveryRequests => Set<CertificateRecoveryRequest>();

    public DbSet<StorageProfile> StorageProfiles => Set<StorageProfile>();

    public DbSet<StorageObject> StorageObjects => Set<StorageObject>();

    public DbSet<StorageCredential> StorageCredentials => Set<StorageCredential>();

    public DbSet<StorageQuotaReservation> StorageQuotaReservations => Set<StorageQuotaReservation>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.OnModelCreating(modelBuilder);

        foreach (var assembly in ModuleConfigurationAssemblies)
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }

        var applyFilter = typeof(CloudVnaDbContext)
            .GetMethod(nameof(ApplyTenantQueryFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(ITenantScoped).IsAssignableFrom(entityType.ClrType)) continue;
            applyFilter.MakeGenericMethod(entityType.ClrType).Invoke(this, [modelBuilder]);
        }
    }

    private void ApplyTenantQueryFilter<TEntity>(ModelBuilder modelBuilder) where TEntity : class, ITenantScoped =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(entity => entity.TenantId == CurrentTenantId);
}
