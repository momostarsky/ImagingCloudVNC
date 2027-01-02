using CloudVNA.Infrastructure.Persistence.Rls;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M2-T01-S03/S04：tenancy.role / tenancy.role_permission 的 RLS ENABLE+FORCE 与跨租户隔离。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class TenancyRbacRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid RoleA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid RoleB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T01-S03")]
    public async Task Tenancy_role_tables_enforce_rls_cross_tenant_isolation_and_fail_closed_without_context()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            await fixture.ExecuteSuperuserAsync(
                "INSERT INTO tenancy.role(tenant_id, id, code, display_name, is_system) VALUES " +
                "(@tenantA, @roleA, 'Doctor', 'Doctor', true), (@tenantB, @roleB, 'Doctor', 'Doctor', true);" +
                "INSERT INTO tenancy.role_permission(tenant_id, id, role_id, permission_code) VALUES " +
                "(@tenantA, @permA, @roleA, 'study.read'), (@tenantB, @permB, @roleB, 'study.read');",
                ("tenantA", TenantA), ("roleA", RoleA), ("permA", Guid.NewGuid()),
                ("tenantB", TenantB), ("roleB", RoleB), ("permB", Guid.NewGuid()));

            await using (var raw = await fixture.OpenAsync("postgres"))
            {
                Assert.Equal(2, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_tables WHERE schemaname='tenancy' AND tablename IN ('role','role_permission')"));
                Assert.Equal(2, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace " +
                    "WHERE n.nspname='tenancy' AND c.relname IN ('role','role_permission') " +
                    "AND c.relrowsecurity AND c.relforcerowsecurity"));
                Assert.Equal(2, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname='tenancy' AND tablename IN ('role','role_permission') " +
                    "AND policyname='tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'"));
                var readiness = await RlsReadinessCheck.EvaluateAsync(raw);
                Assert.True(readiness.IsHealthy, string.Join(" | ", readiness.Failures));
            }

            await using (var app = await fixture.OpenAsync("cvna_app"))
            {
                // 无上下文 fail-closed：0 行可见、写入被拒。
                Assert.Equal(0, await ScalarLongAsync(app, "SELECT count(*) FROM tenancy.role"));
                Assert.Equal(0, await ScalarLongAsync(app, "SELECT count(*) FROM tenancy.role_permission"));
                var denied = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
                    RlsDatabaseFixture.ExecuteAsync(app,
                        "INSERT INTO tenancy.role(tenant_id, id, code, display_name, is_system) VALUES " +
                        $"('{TenantA}', '{Guid.NewGuid()}', 'NoCtx', 'NoCtx', false)"));
                Assert.Equal("42501", denied.SqlState);

                await RlsDatabaseFixture.ExecuteAsync(app, $"SELECT set_config('app.tenant_id', '{TenantA:D}', false)");
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM tenancy.role"));
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM tenancy.role_permission"));
                Assert.Equal(0, await ScalarLongAsync(app,
                    $"SELECT count(*) FROM tenancy.role WHERE tenant_id = '{TenantB:D}'"));
                Assert.Equal(0, await ScalarLongAsync(app,
                    $"SELECT count(*) FROM tenancy.role_permission WHERE tenant_id = '{TenantB:D}'"));

                // 跨租户写入被 WITH CHECK 拒绝。
                var crossTenantWrite = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
                    RlsDatabaseFixture.ExecuteAsync(app,
                        "INSERT INTO tenancy.role(tenant_id, id, code, display_name, is_system) VALUES " +
                        $"('{TenantB}', '{Guid.NewGuid()}', 'Cross', 'Cross', false)"));
                Assert.Equal("42501", crossTenantWrite.SqlState);

                await RlsDatabaseFixture.ExecuteAsync(app, $"SELECT set_config('app.tenant_id', '{TenantB:D}', false)");
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM tenancy.role"));
                Assert.Equal(0, await ScalarLongAsync(app,
                    $"SELECT count(*) FROM tenancy.role WHERE tenant_id = '{TenantA:D}'"));
            }

            output.WriteLine(
                "T01_S03_RLS=PASS rls_forced_tables=2 policies=2 no_context_rows=0/0 cross_tenant_reads=0 " +
                "cross_tenant_writes_denied=2 readiness_healthy=true");
        });
    }

    private static async Task<long> ScalarLongAsync(System.Data.Common.DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
