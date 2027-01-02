using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Storage.Application.Orphans;

namespace CloudVNA.WorkerHost;

/// <summary>
/// WorkerHost Orphan GC 后台任务：按配置周期以 SystemJob 租户上下文执行一次批次；
/// 默认 dry-run（DryRun=true），只有显式关闭 dry-run 才真正删除；异常不终止宿主循环。
/// </summary>
public sealed class OrphanGcBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OrphanGcBackgroundService> _logger;

    public OrphanGcBackgroundService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<OrphanGcBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = _configuration.GetValue<int?>("Storage:Gc:IntervalSeconds") ?? 3600;
        if (intervalSeconds <= 0)
        {
            throw new InvalidOperationException("Storage:Gc:IntervalSeconds 必须大于 0。");
        }

        var interval = TimeSpan.FromSeconds(intervalSeconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Orphan GC cycle failed; next attempt after {IntervalSeconds}s", intervalSeconds);
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        var tenantId = ParseGuid("Storage:Gc:TenantId");
        var profileId = ParseGuid("Storage:Gc:StorageProfileId");
        var graceHours = _configuration.GetValue<double?>("Storage:Gc:GraceHours") ?? 24;
        if (graceHours < 0)
        {
            throw new InvalidOperationException("Storage:Gc:GraceHours 不能为负数。");
        }

        var dryRun = _configuration.GetValue<bool?>("Storage:Gc:DryRun") ?? true;
        using var scope = _scopeFactory.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<ITenantContextAccessor>();
        var runner = scope.ServiceProvider.GetRequiredService<IOrphanGcRunner>();
        var jobId = Guid.NewGuid();
        using (accessor.Push(new SystemJobTenantContext(tenantId, jobId: jobId)))
        {
            var result = await runner.RunAsync(
                new OrphanGcRequest(
                    profileId,
                    TimeSpan.FromHours(graceHours),
                    dryRun,
                    correlationId: jobId),
                cancellationToken);
            _logger.LogInformation(
                "Orphan GC batch {BatchId} dryRun={DryRun} candidates={Candidates} deleted={Deleted} failed={Failed}",
                result.BatchId,
                result.DryRun,
                result.DryRunReport.WouldDelete.Count,
                result.DeletedKeys.Count,
                result.Failures.Count);
        }
    }

    private Guid ParseGuid(string key)
    {
        var raw = _configuration[key];
        return Guid.TryParse(raw, out var value) && value != Guid.Empty
            ? value
            : throw new InvalidOperationException($"配置项 {key} 必须为非空 Guid。");
    }
}
