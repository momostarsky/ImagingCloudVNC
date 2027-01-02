using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M2-T04：gateways schema 三张表的 RLS ENABLE+FORCE、跨租户隔离与同租户 AE 唯一约束。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class GatewaysRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid GatewayA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid GatewayB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T04-S01")]
    public async Task Gateways_tables_enforce_rls_cross_tenant_isolation_and_per_tenant_ae_uniqueness()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            await fixture.ExecuteSuperuserAsync(
                "INSERT INTO gateways.gateway(tenant_id, id, name, status, registered_at, updated_at) VALUES " +
                "(@tenantA, @gwA, 'GW-A', 'Active', now(), now()), (@tenantB, @gwB, 'GW-B', 'Active', now(), now());" +
                "INSERT INTO gateways.calling_ae_binding(tenant_id, id, gateway_id, calling_ae_title, bound_at) VALUES " +
                "(@tenantA, @bindA, @gwA, 'AE_SHARED', now()), (@tenantB, @bindB, @gwB, 'AE_SHARED', now());" +
                "INSERT INTO gateways.gateway_callback_profile(tenant_id, id, gateway_id, callback_ae_title, host, port, tls_fingerprint_sha256, max_concurrency, registered_at) VALUES " +
                "(@tenantA, @profA, @gwA, 'CB_A', 'cb-a.local', 2762, repeat('a',64), 4, now()), " +
                "(@tenantB, @profB, @gwB, 'CB_B', 'cb-b.local', 2762, repeat('b',64), 4, now());",
                ("tenantA", TenantA), ("gwA", GatewayA), ("bindA", Guid.NewGuid()), ("profA", Guid.NewGuid()),
                ("tenantB", TenantB), ("gwB", GatewayB), ("bindB", Guid.NewGuid()), ("profB", Guid.NewGuid()));

            await using (var raw = await fixture.OpenAsync("postgres"))
            {
                Assert.Equal(3, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace " +
                    "WHERE n.nspname='gateways' AND c.relname IN ('gateway','calling_ae_binding','gateway_callback_profile') " +
                    "AND c.relrowsecurity AND c.relforcerowsecurity"));
                Assert.Equal(3, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname='gateways' " +
                    "AND tablename IN ('gateway','calling_ae_binding','gateway_callback_profile') " +
                    "AND policyname='tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'"));
                var readiness = await CloudVNA.Infrastructure.Persistence.Rls.RlsReadinessCheck.EvaluateAsync(raw);
                Assert.True(readiness.IsHealthy, string.Join(" | ", readiness.Failures));
            }

            await using (var app = await fixture.OpenAsync("cvna_app"))
            {
                Assert.Equal(0, await ScalarLongAsync(app, "SELECT count(*) FROM gateways.gateway"));
                await RlsDatabaseFixture.ExecuteAsync(app, $"SELECT set_config('app.tenant_id', '{TenantA:D}', false)");
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM gateways.gateway"));
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM gateways.calling_ae_binding"));
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM gateways.gateway_callback_profile"));
                Assert.Equal(0, await ScalarLongAsync(app, $"SELECT count(*) FROM gateways.gateway WHERE tenant_id = '{TenantB:D}'"));

                var duplicateAe = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
                    RlsDatabaseFixture.ExecuteAsync(app,
                        "INSERT INTO gateways.calling_ae_binding(tenant_id, id, gateway_id, calling_ae_title, bound_at) VALUES " +
                        $"('{TenantA:D}', '{Guid.NewGuid()}', '{GatewayA:D}', 'AE_SHARED', now())"));
                Assert.Equal("23505", duplicateAe.SqlState);

                var crossTenantWrite = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
                    RlsDatabaseFixture.ExecuteAsync(app,
                        "INSERT INTO gateways.gateway(tenant_id, id, name, status, registered_at, updated_at) VALUES " +
                        $"('{TenantB:D}', '{Guid.NewGuid()}', 'CROSS', 'Active', now(), now())"));
                Assert.Equal("42501", crossTenantWrite.SqlState);

                await RlsDatabaseFixture.ExecuteAsync(app, $"SELECT set_config('app.tenant_id', '{TenantB:D}', false)");
                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM gateways.gateway"));
                Assert.Equal(0, await ScalarLongAsync(app, $"SELECT count(*) FROM gateways.gateway WHERE tenant_id = '{TenantA:D}'"));
            }

            output.WriteLine(
                "T04_GATEWAYS_RLS=PASS rls_forced_tables=3 policies=3 no_context_rows=0 cross_tenant_reads=0 " +
                "duplicate_ae_same_tenant_denied=1 same_ae_cross_tenant_allowed=2 readiness_healthy=true");
        });
    }

    private static async Task<long> ScalarLongAsync(System.Data.Common.DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
