using System.Data;
using System.Data.Common;

namespace CloudVNA.Infrastructure.Persistence.Rls;

/// <summary>RLS 原语自检结果；非健康时携带阻断原因清单。</summary>
public sealed record RlsReadinessResult(bool IsHealthy, IReadOnlyList<string> Failures)
{
    public static RlsReadinessResult Healthy { get; } = new(true, Array.Empty<string>());

    public static RlsReadinessResult FromFailures(IEnumerable<string> failures)
    {
        var list = failures.ToList();
        return list.Count == 0 ? Healthy : new RlsReadinessResult(false, list);
    }
}

/// <summary>
/// 启动/迁移自检原语：校验运行角色属性（TC-MT-001）与租户表 RLS ENABLE+FORCE、Policy 完备性（TC-MT-002）。
/// 任一项不满足即返回非健康结果，供启动健康检查或 CI 迁移门禁拒绝就绪/阻断。
/// </summary>
public static class RlsReadinessCheck
{
    public static readonly IReadOnlyList<string> DefaultRuntimeRoles = new[] { "cvna_app", "cvna_worker" };

    // 平台目录表白名单：允许不含 tenant_id 的纯平台表；新增白名单必须经架构评审。
    private static readonly HashSet<string> PlatformOnlyTableWhitelist = new(StringComparer.Ordinal) { "tenancy.tenant" };

    public static async Task<RlsReadinessResult> EvaluateAsync(
        DbConnection connection, IReadOnlyCollection<string>? runtimeRoles = null, CancellationToken cancellationToken = default)
    {
        var roles = Prepare(connection, runtimeRoles);
        var failures = new List<string>();
        await CollectRolesAsync(connection, roles, failures, cancellationToken).ConfigureAwait(false);
        await CollectPoliciesAsync(connection, roles, failures, cancellationToken).ConfigureAwait(false);
        return RlsReadinessResult.FromFailures(failures);
    }

    public static async Task<RlsReadinessResult> CheckRolesAsync(
        DbConnection connection, IReadOnlyCollection<string>? runtimeRoles = null, CancellationToken cancellationToken = default)
    {
        var failures = new List<string>();
        await CollectRolesAsync(connection, Prepare(connection, runtimeRoles), failures, cancellationToken).ConfigureAwait(false);
        return RlsReadinessResult.FromFailures(failures);
    }

    public static async Task<RlsReadinessResult> CheckPoliciesAsync(
        DbConnection connection, IReadOnlyCollection<string>? runtimeRoles = null, CancellationToken cancellationToken = default)
    {
        var failures = new List<string>();
        await CollectPoliciesAsync(connection, Prepare(connection, runtimeRoles), failures, cancellationToken).ConfigureAwait(false);
        return RlsReadinessResult.FromFailures(failures);
    }

    private static IReadOnlyList<string> Prepare(DbConnection connection, IReadOnlyCollection<string>? runtimeRoles)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (connection.State != ConnectionState.Open)
            throw new InvalidOperationException("RLS 自检要求数据库连接已打开。");
        var roles = runtimeRoles is { Count: > 0 }
            ? runtimeRoles.Where(role => !string.IsNullOrWhiteSpace(role)).Distinct(StringComparer.Ordinal).ToList()
            : DefaultRuntimeRoles.ToList();
        return roles.Count > 0 ? roles : throw new ArgumentException("运行角色集合不能为空。", nameof(runtimeRoles));
    }

    private static async Task CollectRolesAsync(
        DbConnection connection, IReadOnlyList<string> roles, List<string> failures, CancellationToken cancellationToken)
    {
        var attributes = new Dictionary<string, (bool Super, bool Bypass, bool CreateRole, bool CreateDb)>(StringComparer.Ordinal);
        var ownedTables = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT rolname, rolsuper, rolbypassrls, rolcreaterole, rolcreatedb FROM pg_roles";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                attributes[reader.GetString(0)] = (reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4));
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT r.rolname, n.nspname || '.' || c.relname FROM pg_class c " +
                "JOIN pg_namespace n ON n.oid = c.relnamespace JOIN pg_roles r ON r.oid = c.relowner " +
                "WHERE c.relkind IN ('r', 'p') AND n.nspname NOT IN ('pg_catalog', 'information_schema') " +
                "AND n.nspname NOT LIKE 'pg_toast%' ORDER BY 2";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var owner = reader.GetString(0);
                if (!ownedTables.TryGetValue(owner, out var tables))
                    ownedTables[owner] = tables = new List<string>();
                tables.Add(reader.GetString(1));
            }
        }

        foreach (var role in roles)
        {
            if (!attributes.TryGetValue(role, out var attribute))
            {
                failures.Add($"运行角色 {role} 不存在");
                continue;
            }

            if (attribute.Super) failures.Add($"运行角色 {role} 不得具有 SUPERUSER 属性");
            if (attribute.Bypass) failures.Add($"运行角色 {role} 不得具有 BYPASSRLS 属性");
            if (attribute.CreateRole) failures.Add($"运行角色 {role} 不得具有 CREATEROLE 属性");
            if (attribute.CreateDb) failures.Add($"运行角色 {role} 不得具有 CREATEDB 属性");
            if (ownedTables.TryGetValue(role, out var tables))
                failures.Add($"运行角色 {role} 不得拥有任何业务表：{string.Join(", ", tables)}");
        }
    }

    private static async Task CollectPoliciesAsync(
        DbConnection connection, IReadOnlyList<string> roles, List<string> failures, CancellationToken cancellationToken)
    {
        var tables = new List<(string Schema, string Name, bool Rls, bool Force)>();
        var tenantIdTables = new HashSet<string>(StringComparer.Ordinal);
        var policies = new Dictionary<string, List<(string Permissive, HashSet<string> Roles, string Cmd, string? Qual, string? WithCheck)>>(StringComparer.Ordinal);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT n.nspname, c.relname, c.relrowsecurity, c.relforcerowsecurity FROM pg_class c " +
                "JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relkind IN ('r', 'p') " +
                "AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg_toast%' ORDER BY 1, 2";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                tables.Add((reader.GetString(0), reader.GetString(1), reader.GetBoolean(2), reader.GetBoolean(3)));
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT DISTINCT n.nspname, c.relname FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid " +
                "JOIN pg_namespace n ON n.oid = c.relnamespace WHERE a.attname = 'tenant_id' AND a.attnum > 0 " +
                "AND NOT a.attisdropped AND c.relkind IN ('r', 'p') " +
                "AND n.nspname NOT IN ('pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg_toast%'";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                tenantIdTables.Add($"{reader.GetString(0)}.{reader.GetString(1)}");
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT schemaname, tablename, policyname, permissive, array_to_string(roles, ','), cmd, qual, with_check " +
                "FROM pg_policies WHERE schemaname NOT IN ('pg_catalog', 'information_schema')";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var key = $"{reader.GetString(0)}.{reader.GetString(1)}";
                if (!policies.TryGetValue(key, out var list))
                    policies[key] = list = new List<(string, HashSet<string>, string, string?, string?)>();
                var policyRoles = reader.IsDBNull(4)
                    ? new HashSet<string>(StringComparer.Ordinal)
                    : reader.GetString(4).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .ToHashSet(StringComparer.Ordinal);
                list.Add((
                    reader.GetString(3), policyRoles, reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7)));
            }
        }

        var tenantTableCount = 0;
        foreach (var table in tables)
        {
            var key = $"{table.Schema}.{table.Name}";
            if (table.Schema == "public" && table.Name == "__EFMigrationsHistory")
                continue;

            if (!tenantIdTables.Contains(key))
            {
                if (!PlatformOnlyTableWhitelist.Contains(key))
                    failures.Add($"业务表 {key} 缺少 tenant_id 列且未登记平台表白名单");
                continue;
            }

            tenantTableCount++;
            if (!table.Rls) failures.Add($"租户表 {key} 未启用 RLS（relrowsecurity=false）");
            if (!table.Force) failures.Add($"租户表 {key} 未 FORCE RLS（relforcerowsecurity=false）");
            if (!policies.TryGetValue(key, out var tablePolicies))
                tablePolicies = new List<(string, HashSet<string>, string, string?, string?)>();
            if (tablePolicies.Any(policy => policy.Roles.Contains("public")))
                failures.Add($"租户表 {key} 存在对 PUBLIC 开放的 Policy");

            var covered = tablePolicies.Any(policy =>
                string.Equals(policy.Permissive, "PERMISSIVE", StringComparison.OrdinalIgnoreCase)
                && string.Equals(policy.Cmd, "ALL", StringComparison.OrdinalIgnoreCase)
                && roles.All(policy.Roles.Contains)
                && policy.Qual?.Contains("app.tenant_id", StringComparison.OrdinalIgnoreCase) == true
                && policy.WithCheck?.Contains("app.tenant_id", StringComparison.OrdinalIgnoreCase) == true);
            if (!covered)
            {
                failures.Add(
                    $"租户表 {key} 缺少同时限定角色 {string.Join("/", roles)}、USING 与 WITH CHECK 均引用 app.tenant_id 的 PERMISSIVE FOR ALL Policy");
            }
        }

        if (tenantTableCount == 0)
            failures.Add("未发现任何含 tenant_id 的租户表，RLS 完备性自检不能通过");
    }
}
