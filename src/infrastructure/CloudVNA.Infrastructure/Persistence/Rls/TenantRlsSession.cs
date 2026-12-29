using Microsoft.EntityFrameworkCore;

namespace CloudVNA.Infrastructure.Persistence.Rls;

/// <summary>
/// PostgreSQL 事务级租户 RLS 上下文机制：仅允许在显式事务内通过参数化
/// <c>set_config(..., true)</c> 设置 <c>app.tenant_id</c>，事务结束自动失效。
/// </summary>
public static class TenantRlsSession
{
    public const string TenantIdSetting = "app.tenant_id";

    public static async Task SetLocalAsync(
        DbContext dbContext,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);

        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("tenant_id 不能为空；缺失上下文时拒绝执行。", nameof(tenantId));
        }

        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("SET LOCAL app.tenant_id 必须在显式数据库事务内执行。");
        }

        var tenantIdValue = tenantId.ToString("D");
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config({TenantIdSetting}, {tenantIdValue}, true)",
            cancellationToken);
        if (dbContext is CloudVnaDbContext context)
        {
            context.ApplySessionTenant(tenantId);
        }
    }
}
