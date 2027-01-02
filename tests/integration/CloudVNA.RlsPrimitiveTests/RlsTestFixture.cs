using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CloudVNA.RlsPrimitiveTests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RlsPrimitiveTestCollection : ICollectionFixture<RlsDatabaseFixture>
{
    public const string Name = "rls-primitive";
}

/// <summary>
/// 真实 PostgreSQL 16 测试夹具：测试库由 scripts/postgres/run-rls-primitive-tests.sh 启动并通过
/// 环境变量 CLOUDVNA_RLS_TEST_POSTGRES 提供 postgres 超级用户连接串；本夹具以 cvna_migrator
/// 应用迁移，并在每个用例前后用超级用户清理/构造合成数据，SUT 连接全部使用非 Owner/NOBYPASSRLS 角色。
/// </summary>
public sealed class RlsDatabaseFixture : IAsyncLifetime
{
    public const string ConnectionStringEnvironmentVariable = "CLOUDVNA_RLS_TEST_POSTGRES";
    private const string DefaultConnectionString =
        "Host=127.0.0.1;Port=55443;Database=cloudvna_rls_test;Pooling=false";

    private readonly string _baseConnectionString;

    public RlsDatabaseFixture()
    {
        _baseConnectionString =
            Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable) ?? DefaultConnectionString;
        var builder = new NpgsqlConnectionStringBuilder(_baseConnectionString);
        if (string.IsNullOrWhiteSpace(builder.Host) || string.IsNullOrWhiteSpace(builder.Database))
        {
            throw new InvalidOperationException(
                $"环境变量 {ConnectionStringEnvironmentVariable} 必须是包含 Host/Port/Database 的 PostgreSQL 连接串。");
        }
    }

    public async Task InitializeAsync()
    {
        await VerifyPostgreSql16Async();

        var options = new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(
                BuildConnectionString("cvna_migrator"),
                npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .Options;
        await using var context = new CloudVnaDbContext(options);
        await context.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public string BuildConnectionString(
        string username,
        Action<NpgsqlConnectionStringBuilder>? customize = null)
    {
        var builder = new NpgsqlConnectionStringBuilder(_baseConnectionString)
        {
            Username = username,
            Pooling = false,
        };
        customize?.Invoke(builder);
        return builder.ConnectionString;
    }

    public DbContextOptions<CloudVnaDbContext> CreateOptions(
        string username,
        Action<NpgsqlConnectionStringBuilder>? customize = null,
        bool includeCommandGuard = true)
    {
        var builder = new DbContextOptionsBuilder<CloudVnaDbContext>();
        builder.UseNpgsql(
            BuildConnectionString(username, customize),
            npgsql => npgsql.SetPostgresVersion(new Version(16, 0)));
        if (includeCommandGuard)
        {
            builder.AddInterceptors(new TenantRlsCommandInterceptor());
        }

        return builder.Options;
    }

    public async Task<NpgsqlConnection> OpenAsync(
        string username,
        Action<NpgsqlConnectionStringBuilder>? customize = null)
    {
        var connection = new NpgsqlConnection(BuildConnectionString(username, customize));
        await connection.OpenAsync();
        return connection;
    }

    public async Task RunIsolatedAsync(Func<Task> testBody)
    {
        await ResetStateAsync();
        try
        {
            await testBody();
        }
        finally
        {
            await ResetStateAsync();
        }
    }

    /// <summary>清理合成业务数据、测试临时表与临时角色；仅测试夹具使用超级用户执行。</summary>
    public async Task ResetStateAsync()
    {
        await using var connection = await OpenAsync("postgres");
        await using var command = connection.CreateCommand();
        command.CommandText = """
            ALTER TABLE audit.audit_log DISABLE TRIGGER trg_audit_log_no_update_delete;
            ALTER TABLE audit.audit_log DISABLE TRIGGER trg_audit_log_no_truncate;
            TRUNCATE audit.audit_log;
            ALTER TABLE audit.audit_log ENABLE TRIGGER trg_audit_log_no_update_delete;
            ALTER TABLE audit.audit_log ENABLE TRIGGER trg_audit_log_no_truncate;
            DELETE FROM events.inbox_message;
            DELETE FROM events.outbox_message;
            DELETE FROM storage.storage_object;
            DELETE FROM storage.storage_quota_reservation;
            DELETE FROM storage.storage_credential;
            DELETE FROM identity.certificate_recovery_request;
            DELETE FROM identity.certificate_credential;
            DELETE FROM gateways.enrollment_token;
            DELETE FROM gateways.gateway_callback_profile;
            DELETE FROM gateways.calling_ae_binding;
            DELETE FROM gateways.gateway;
            DELETE FROM storage.storage_profile;
            DELETE FROM tenancy.platform_access_ticket;
            DELETE FROM tenancy.role_permission;
            DELETE FROM tenancy.role;
            DELETE FROM tenancy.role_assignment;
            DELETE FROM tenancy.membership;
            DELETE FROM tenancy.tenant;

            DO $$
            DECLARE
                item record;
            BEGIN
                FOR item IN
                    SELECT tablename FROM pg_tables
                    WHERE schemaname = 'tenancy' AND tablename LIKE 'tc_mt_%'
                LOOP
                    EXECUTE format('DROP TABLE IF EXISTS tenancy.%I CASCADE', item.tablename);
                END LOOP;

                FOR item IN
                    SELECT rolname FROM pg_roles
                    WHERE rolname LIKE 'cvna_tc_%'
                LOOP
                    EXECUTE format('DROP OWNED BY %I', item.rolname);
                    EXECUTE format('DROP ROLE %I', item.rolname);
                END LOOP;
            END
            $$;
            """;
        await command.ExecuteNonQueryAsync();
    }

    public async Task<(Guid MembershipId, Guid RoleAssignmentId)> SeedTenantAsync(
        Guid tenantId,
        string roleCode = "Doctor")
    {
        var membershipId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var roleAssignmentId = Guid.NewGuid();
        await using var connection = await OpenAsync("postgres");
        await ExecuteAsync(
            connection,
            "INSERT INTO tenancy.tenant(id, status, country, time_zone) VALUES (@tenantId, 'Active', 'US', 'UTC')",
            ("tenantId", tenantId));
        await ExecuteAsync(
            connection,
            "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES (@tenantId, @id, @userId, 'Active')",
            ("tenantId", tenantId),
            ("id", membershipId),
            ("userId", userId));
        await ExecuteAsync(
            connection,
            "INSERT INTO tenancy.role_assignment(tenant_id, id, membership_id, role_code) VALUES (@tenantId, @id, @membershipId, @roleCode)",
            ("tenantId", tenantId),
            ("id", roleAssignmentId),
            ("membershipId", membershipId),
            ("roleCode", roleCode));
        return (membershipId, roleAssignmentId);
    }

    public async Task SeedTenantBatchAsync(IEnumerable<Guid> tenantIds, string roleCode = "Doctor")
    {
        await using var connection = await OpenAsync("postgres");
        foreach (var tenantId in tenantIds)
        {
            var membershipId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var roleAssignmentId = Guid.NewGuid();
            await ExecuteAsync(
                connection,
                "INSERT INTO tenancy.tenant(id, status, country, time_zone) VALUES (@tenantId, 'Active', 'US', 'UTC')",
                ("tenantId", tenantId));
            await ExecuteAsync(
                connection,
                "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES (@tenantId, @id, @userId, 'Active')",
                ("tenantId", tenantId),
                ("id", membershipId),
                ("userId", userId));
            await ExecuteAsync(
                connection,
                "INSERT INTO tenancy.role_assignment(tenant_id, id, membership_id, role_code) VALUES (@tenantId, @id, @membershipId, @roleCode)",
                ("tenantId", tenantId),
                ("id", roleAssignmentId),
                ("membershipId", membershipId),
                ("roleCode", roleCode));
        }
    }

    public async Task ExecuteSuperuserAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync("postgres");
        await ExecuteAsync(connection, sql, parameters);
    }

    public async Task<T> ScalarSuperuserAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync("postgres");
        return await ScalarAsync<T>(connection, sql, parameters);
    }

    public static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(connection, null, sql, parameters);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task ExecuteAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        await command.ExecuteNonQueryAsync();
    }

    public static async Task<T> ScalarAsync<T>(
        NpgsqlConnection connection,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(connection, null, sql, parameters);
        return ReadScalar<T>(await command.ExecuteScalarAsync());
    }

    public static async Task<T> ScalarAsync<T>(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        return ReadScalar<T>(await command.ExecuteScalarAsync());
    }

    public static async Task<string?> ScalarNullableStringAsync(
        NpgsqlConnection connection,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(connection, null, sql, parameters);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    public static async Task<string?> ScalarNullableStringAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    public static async Task<List<Guid>> QueryGuidsAsync(
        NpgsqlConnection connection,
        string sql,
        params (string Name, object Value)[] parameters)
        => await QueryGuidsAsync(connection, null, sql, parameters);

    public static async Task<List<Guid>> QueryGuidsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        var values = new List<Guid>();
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetGuid(0));
        }

        return values;
    }

    private static T ReadScalar<T>(object? value)
    {
        if (value is null || value is DBNull)
        {
            throw new InvalidOperationException($"查询返回 NULL，无法转换为 {typeof(T).Name}。");
        }

        return (T)Convert.ChangeType(value, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<RlsReadinessResult> RunReadinessCheckAsync(
        string username,
        IReadOnlyCollection<string>? runtimeRoles = null)
    {
        await using var connection = await OpenAsync(username);
        return await RlsReadinessCheck.EvaluateAsync(connection, runtimeRoles);
    }

    private async Task VerifyPostgreSql16Async()
    {
        await using var connection = await OpenAsync("postgres");
        var versionNumber = await ScalarAsync<int>(
            connection,
            "SELECT current_setting('server_version_num')::int");
        if (versionNumber < 160000 || versionNumber >= 170000)
        {
            throw new InvalidOperationException($"RLS 原语测试要求 PostgreSQL 16，当前 server_version_num={versionNumber}。");
        }
    }

    private static NpgsqlCommand CreateCommand(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        if (transaction is not null)
        {
            command.Transaction = transaction;
        }

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }
}
