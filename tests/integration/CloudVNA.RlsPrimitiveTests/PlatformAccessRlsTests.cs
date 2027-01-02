using CloudVNA.Infrastructure.Persistence.Rls;
using Npgsql;
using Xunit;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M2-T09-S02：cvna_platform_ops 独立角色最小权限、NOBYPASSRLS 与平台工单绑定 RLS。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class PlatformAccessRlsTests(RlsDatabaseFixture fixture)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T09-S02")]
    public async Task Platform_ops_role_is_least_privilege_no_bypass_and_rls_requires_ticket_binding()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var ticketId = Guid.NewGuid();
            var requestedBy = Guid.NewGuid();
            var approvedBy = Guid.NewGuid();
            await fixture.ExecuteSuperuserAsync(
                "INSERT INTO tenancy.platform_access_ticket(" +
                "tenant_id, id, status, requested_by, requested_at, reason_code, permissions, expires_at, approved_by, approved_at) " +
                "VALUES (@tenantId, @id, 'Approved', @requestedBy, now(), 'ops-check', ARRAY['certificate.read'], now() + interval '1 hour', @approvedBy, now())",
                ("tenantId", TenantA), ("id", ticketId), ("requestedBy", requestedBy), ("approvedBy", approvedBy));

            await using (var raw = await fixture.OpenAsync("postgres"))
            {
                var roleCheck = await RlsReadinessCheck.CheckRolesAsync(raw, ["cvna_platform_ops"]);
                Assert.True(roleCheck.IsHealthy, string.Join(" | ", roleCheck.Failures));
                Assert.False(await ScalarBoolAsync(raw, "SELECT rolsuper FROM pg_roles WHERE rolname = 'cvna_platform_ops'"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT rolbypassrls FROM pg_roles WHERE rolname = 'cvna_platform_ops'"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT rolcreatedb FROM pg_roles WHERE rolname = 'cvna_platform_ops'"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT rolcreaterole FROM pg_roles WHERE rolname = 'cvna_platform_ops'"));
                Assert.Equal(0, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace JOIN pg_roles r ON r.oid = c.relowner " +
                    "WHERE r.rolname = 'cvna_platform_ops' AND c.relkind IN ('r','p') AND n.nspname NOT IN ('pg_catalog','information_schema')"));

                // 最小表权限：仅工单表与证书凭证表有受限 DML，其他业务表无权限。
                Assert.True(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'tenancy.platform_access_ticket', 'SELECT')"));
                Assert.True(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'tenancy.platform_access_ticket', 'INSERT')"));
                Assert.True(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'tenancy.platform_access_ticket', 'UPDATE')"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'tenancy.platform_access_ticket', 'DELETE')"));
                Assert.True(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'identity.certificate_credential', 'SELECT')"));
                Assert.True(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'identity.certificate_credential', 'UPDATE')"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'identity.certificate_credential', 'DELETE')"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'tenancy.membership', 'SELECT')"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT has_table_privilege('cvna_platform_ops', 'storage.storage_profile', 'SELECT')"));
                Assert.False(await ScalarBoolAsync(raw, "SELECT has_schema_privilege('cvna_platform_ops', 'storage', 'USAGE')"));

                // 平台策略与租户策略并存，且不对 PUBLIC 开放。
                Assert.Equal(2, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname = 'tenancy' AND tablename = 'platform_access_ticket' " +
                    "AND policyname IN ('tenant_isolation_policy', 'platform_ops_policy')"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname = 'tenancy' AND tablename = 'platform_access_ticket' " +
                    "AND policyname = 'platform_ops_policy' AND 'cvna_platform_ops' = ANY(roles) " +
                    "AND qual LIKE '%app.platform_ops%' AND qual LIKE '%app.platform_ticket%' AND with_check LIKE '%app.platform_ticket%'"));
                Assert.Equal(0, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname IN ('tenancy','identity') AND 'public' = ANY(roles)"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
                    "WHERE n.nspname = 'tenancy' AND c.relname = 'platform_access_ticket' AND c.relrowsecurity AND c.relforcerowsecurity"));
            }

            await using (var ops = await fixture.OpenAsync("cvna_platform_ops"))
            {
                // 无 GUC：RLS 默认拒绝 0 行。
                Assert.Equal(0, await ScalarLongAsync(ops, "SELECT count(*) FROM tenancy.platform_access_ticket"));

                // 仅设置租户与平台标志但无工单号：仍 0 行。
                await ExecuteAsync(ops, $"SELECT set_config('app.tenant_id', '{TenantA:D}', false), set_config('app.platform_ops', 'on', false)");
                Assert.Equal(0, await ScalarLongAsync(ops, "SELECT count(*) FROM tenancy.platform_access_ticket"));

                // 绑定租户 + 平台标志 + 工单号：可见目标租户工单 1 行。
                await ExecuteAsync(ops, $"SELECT set_config('app.platform_ticket', '{ticketId:D}', false)");
                Assert.Equal(1, await ScalarLongAsync(ops, "SELECT count(*) FROM tenancy.platform_access_ticket"));
                Assert.Equal(1, await ScalarLongAsync(ops,
                    $"SELECT count(*) FROM tenancy.platform_access_ticket WHERE tenant_id = '{TenantA:D}' AND id = '{ticketId:D}'"));

                // 切换租户但不匹配工单目标：0 行。
                await ExecuteAsync(ops, $"SELECT set_config('app.tenant_id', '{TenantB:D}', false)");
                Assert.Equal(0, await ScalarLongAsync(ops, "SELECT count(*) FROM tenancy.platform_access_ticket"));

                // 无权限表访问直接 42501。
                var denied = await Assert.ThrowsAsync<PostgresException>(() =>
                    ExecuteAsync(ops, $"INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES ('{TenantA:D}', '{Guid.NewGuid():D}', '{Guid.NewGuid():D}', 'Active')"));
                Assert.Equal("42501", denied.SqlState);
            }

            await using (var app = await fixture.OpenAsync("cvna_app"))
            {
                await ExecuteAsync(app, $"SELECT set_config('app.tenant_id', '{TenantA:D}', false)");
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM tenancy.platform_access_ticket"));
                await ExecuteAsync(app, $"SELECT set_config('app.tenant_id', '{TenantB:D}', false)");
                Assert.Equal(0, await ScalarLongAsync(app, "SELECT count(*) FROM tenancy.platform_access_ticket"));
                var deniedPlatformWrite = await Assert.ThrowsAsync<PostgresException>(() =>
                    ExecuteAsync(app,
                        "INSERT INTO tenancy.platform_access_ticket(tenant_id, id, status, requested_by, requested_at, reason_code, permissions, expires_at) " +
                        $"VALUES ('{TenantA:D}', '{Guid.NewGuid():D}', 'Pending', '{Guid.NewGuid():D}', now(), 'denied', ARRAY['certificate.read'], now() + interval '1 hour')"));
                Assert.Equal("42501", deniedPlatformWrite.SqlState);
            }
        });
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<long> ScalarLongAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task<bool> ScalarBoolAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToBoolean(await command.ExecuteScalarAsync());
    }
}
