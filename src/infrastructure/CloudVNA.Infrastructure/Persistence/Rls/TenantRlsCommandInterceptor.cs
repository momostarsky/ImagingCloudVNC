using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CloudVNA.Infrastructure.Persistence.Rls;

/// <summary>
/// RLS 原语命令守卫（TC-MT-005）：拦截会话级设置 <c>app.tenant_id</c> 的 SQL
/// （非 LOCAL 的 <c>SET</c> 或 <c>set_config(..., false)</c>），仅放行事务级
/// <c>SET LOCAL</c> / <c>set_config(..., true)</c> 与 <c>RESET</c>。
/// </summary>
public sealed partial class TenantRlsCommandInterceptor : DbCommandInterceptor
{
    public const string ViolationMessage =
        "禁止会话级设置 app.tenant_id；仅允许事务级 SET LOCAL 或 set_config(..., true)。";

    public static bool IsSessionLevelTenantSetting(string? commandText) =>
        !string.IsNullOrWhiteSpace(commandText)
        && (SessionTenantSetPattern().IsMatch(commandText) || SetConfigSessionPattern().IsMatch(commandText));

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Guard(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Guard(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
    {
        Guard(command);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Guard(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
    {
        Guard(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Guard(command);
        return ValueTask.FromResult(result);
    }

    private static void Guard(DbCommand command)
    {
        if (IsSessionLevelTenantSetting(command.CommandText))
        {
            throw new InvalidOperationException(ViolationMessage);
        }
    }

    [GeneratedRegex(@"(?is)\bSET\s+(?!LOCAL\b)(?:SESSION\s+)?app\.tenant_id\b")]
    private static partial Regex SessionTenantSetPattern();

    [GeneratedRegex(@"(?is)\bset_config\s*\(\s*'app\.tenant_id'(?:::text)?\s*,[^;)]*,\s*(?:false|'false')\s*\)")]
    private static partial Regex SetConfigSessionPattern();
}
