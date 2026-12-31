using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CloudVNA.Migrate;

internal static class Program
{
    private const string SyntheticTenantId = "11111111-1111-4111-8111-111111111111";
    private const string SyntheticUserId = "22222222-2222-4222-8222-222222222222";
    private const string SyntheticMembershipId = "33333333-3333-4333-8333-333333333333";
    private const string SyntheticRoleAssignmentId = "44444444-4444-4444-8444-444444444444";

    private static async Task<int> Main()
    {
        var migrateConnection = RequireEnv("CLOUDVNA_MIGRATE_CONNECTION");
        var rlsCheckConnection = RequireEnv("CLOUDVNA_RLS_CHECK_CONNECTION");
        var seedConnection = RequireEnv("CLOUDVNA_SEED_CONNECTION");

        await ApplyMigrationsAsync(migrateConnection);
        await CheckRlsAsync(rlsCheckConnection);
        await VerifySyntheticSeedAsync(seedConnection, rlsCheckConnection);

        Console.WriteLine("CLOUDVNA_MIGRATE_JOB=PASS");
        return 0;
    }

    private static async Task ApplyMigrationsAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(
                connectionString,
                npgsql => npgsql.SetPostgresVersion(new Version(16, 0))
                    .MigrationsAssembly(typeof(CloudVnaDbContext).Assembly.GetName().Name))
            .Options;

        await using var dbContext = new CloudVnaDbContext(options);
        var pendingBefore = (await dbContext.Database.GetPendingMigrationsAsync()).ToList();
        await dbContext.Database.MigrateAsync();
        var applied = (await dbContext.Database.GetAppliedMigrationsAsync()).ToList();
        if (applied.Count == 0)
        {
            throw new InvalidOperationException("迁移完成后未检测到任何已应用迁移。");
        }

        Console.WriteLine($"COMPOSE_MIGRATIONS=PASS applied={applied.Count} pending_before={pendingBefore.Count}");
    }

    private static async Task CheckRlsAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        var result = await RlsReadinessCheck.EvaluateAsync(connection);
        if (!result.IsHealthy)
        {
            foreach (var failure in result.Failures)
            {
                Console.Error.WriteLine($"COMPOSE_RLS_CHECK_FAILURE={failure}");
            }

            throw new InvalidOperationException("RLS 自检未通过。");
        }

        Console.WriteLine("COMPOSE_RLS_CHECK=PASS runtime_roles=cvna_app,cvna_worker");
    }

    private static async Task VerifySyntheticSeedAsync(string seedConnectionString, string appConnectionString)
    {
        var tenantId = Guid.Parse(SyntheticTenantId);
        var userId = Guid.Parse(SyntheticUserId);
        var membershipId = Guid.Parse(SyntheticMembershipId);
        var roleAssignmentId = Guid.Parse(SyntheticRoleAssignmentId);

        await using (var seedConnection = new NpgsqlConnection(seedConnectionString))
        {
            await seedConnection.OpenAsync();

            await ExecuteAsync(
                seedConnection,
                """
                INSERT INTO tenancy.tenant (id, status, country, time_zone)
                VALUES (@tenant, 'Active', 'CN', 'Asia/Shanghai')
                ON CONFLICT (id) DO NOTHING;
                """,
                ("tenant", tenantId));

            await ExecuteAsync(
                seedConnection,
                """
                INSERT INTO tenancy.membership (tenant_id, id, user_id, status)
                VALUES (@tenant, @membership, @user, 'Active')
                ON CONFLICT (tenant_id, id) DO NOTHING;
                """,
                ("tenant", tenantId),
                ("membership", membershipId),
                ("user", userId));

            await ExecuteAsync(
                seedConnection,
                """
                INSERT INTO tenancy.role_assignment (tenant_id, id, membership_id, role_code)
                VALUES (@tenant, @role, @membership, 'Doctor')
                ON CONFLICT (tenant_id, id) DO NOTHING;
                """,
                ("tenant", tenantId),
                ("role", roleAssignmentId),
                ("membership", membershipId));
        }

        await using var appConnection = new NpgsqlConnection(appConnectionString);
        await appConnection.OpenAsync();
        await using var transaction = await appConnection.BeginTransactionAsync();

        var noContextRows = await CountAsync(appConnection, transaction, "SELECT count(*) FROM tenancy.membership;");
        if (noContextRows != 0)
        {
            throw new InvalidOperationException($"RLS 未在无租户上下文时 fail-closed：membership 可见行数={noContextRows}。");
        }

        await SetTenantContextAsync(appConnection, transaction, tenantId);
        var membershipRows = await CountAsync(
            appConnection,
            transaction,
            "SELECT count(*) FROM tenancy.membership WHERE tenant_id = @tenant;",
            ("tenant", tenantId));
        var roleRows = await CountAsync(
            appConnection,
            transaction,
            "SELECT count(*) FROM tenancy.role_assignment WHERE tenant_id = @tenant;",
            ("tenant", tenantId));
        await transaction.RollbackAsync();

        if (membershipRows != 1 || roleRows != 1)
        {
            throw new InvalidOperationException(
                $"合成种子校验失败：membership_rows={membershipRows} role_assignment_rows={roleRows}。");
        }

        Console.WriteLine(
            $"COMPOSE_SYNTHETIC_SEED=PASS tenant_id={SyntheticTenantId} membership_rows={membershipRows} role_assignment_rows={roleRows} rls_no_context_rows={noContextRows}");
    }

    private static async Task ExecuteAsync(
        NpgsqlConnection connection,
        string commandText,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(commandText, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> CountAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string commandText,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(commandText, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task SetTenantContextAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', @tenant, true);",
            connection,
            transaction);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        await command.ExecuteScalarAsync();
    }

    private static string RequireEnv(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"缺少必需环境变量 {name}。");
        }

        return value;
    }
}
