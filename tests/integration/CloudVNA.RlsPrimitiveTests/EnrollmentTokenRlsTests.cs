using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M2-T05-S02/S03：真实 PostgreSQL 下 50 并发原子消费仅 1 成功、RLS 隔离与证据 JSON 生成。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class EnrollmentTokenRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid GatewayA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid GatewayB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T05-S02")]
    public async Task Enrollment_token_pg_atomic_consume_race_50_has_exactly_one_winner_and_rls_isolation()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var tokenHashA = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("token-a"))).ToLowerInvariant();
            var tokenHashB = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("token-b"))).ToLowerInvariant();
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            await fixture.ExecuteSuperuserAsync(
                "INSERT INTO gateways.gateway(tenant_id, id, name, status, registered_at, updated_at) VALUES " +
                "(@tenantA, @gwA, 'GW-A', 'Active', now(), now()), (@tenantB, @gwB, 'GW-B', 'Active', now(), now());" +
                "INSERT INTO gateways.enrollment_token(tenant_id, id, gateway_id, token_hash, purpose, created_at, expires_at) VALUES " +
                "(@tenantA, @tokA, @gwA, @hashA, 'machine-enrollment', now(), now() + interval '10 minutes'), " +
                "(@tenantB, @tokB, @gwB, @hashB, 'machine-enrollment', now(), now() + interval '10 minutes');",
                ("tenantA", TenantA), ("gwA", GatewayA), ("tokA", Guid.NewGuid()), ("hashA", tokenHashA),
                ("tenantB", TenantB), ("gwB", GatewayB), ("tokB", Guid.NewGuid()), ("hashB", tokenHashB));

            await using (var raw = await fixture.OpenAsync("postgres"))
            {
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace " +
                    "WHERE n.nspname='gateways' AND c.relname='enrollment_token' AND c.relrowsecurity AND c.relforcerowsecurity"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname='gateways' AND tablename='enrollment_token' " +
                    "AND policyname='tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'"));
            }

            // 无上下文与跨租户均不可见/不可消费。
            await using (var noContext = await fixture.OpenAsync("cvna_app"))
            {
                Assert.Equal(0, await ConsumeAsync(noContext, null, tokenHashA));
            }

            await using (var wrongTenant = await fixture.OpenAsync("cvna_app"))
            {
                Assert.Equal(0, await ConsumeAsync(wrongTenant, TenantB, tokenHashA));
            }

            var sw = Stopwatch.StartNew();
            var attempts = Enumerable.Range(0, 50).Select(async _ =>
            {
                await using var connection = await fixture.OpenAsync("cvna_app");
                return await ConsumeAsync(connection, TenantA, tokenHashA);
            }).ToArray();
            var affected = await Task.WhenAll(attempts);
            sw.Stop();
            var successes = affected.Count(count => count == 1);
            var rejected = affected.Count(count => count == 0);
            Assert.Equal(1, successes);
            Assert.Equal(49, rejected);

            await using (var verify = await fixture.OpenAsync("postgres"))
            {
                Assert.Equal(1, await ScalarLongAsync(verify,
                    "SELECT count(*) FROM gateways.enrollment_token WHERE tenant_id = '" + TenantA.ToString("D") + "' AND consumed_at IS NOT NULL"));
                Assert.Equal(1, await ScalarLongAsync(verify,
                    "SELECT count(*) FROM gateways.enrollment_token WHERE tenant_id = '" + TenantB.ToString("D") + "' AND consumed_at IS NULL"));
            }

            var evidenceDir = Environment.GetEnvironmentVariable("CLOUDVNA_M2_EVIDENCE_DIR");
            if (!string.IsNullOrWhiteSpace(evidenceDir))
            {
                Directory.CreateDirectory(evidenceDir);
                var payload = new
                {
                    test = "postgres_rls_concurrent_consume",
                    requirement = "CVNA-M2-T05-S02",
                    database = "PostgreSQL 16 local container (cloudvna_rls_test)",
                    role = "cvna_app",
                    attempts = 50,
                    successes,
                    rejectedAlreadyConsumedOrExpired = rejected,
                    elapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 4),
                    recordedAtUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                    tokenHashPrefix = tokenHashA[..12],
                };
                File.WriteAllText(
                    Path.Combine(evidenceDir, "token-race-50-result.json"),
                    JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            }

            output.WriteLine($"T05_TOKEN_RACE=PASS attempts=50 successes={successes} rejected={rejected} elapsed_ms={sw.Elapsed.TotalMilliseconds:F2}");
        });
    }

    private static async Task<int> ConsumeAsync(DbConnection connection, Guid? tenantId, string tokenHash)
    {
        await using var transaction = await connection.BeginTransactionAsync();
        if (tenantId.HasValue)
        {
            await using var setConfig = connection.CreateCommand();
            setConfig.Transaction = transaction;
            setConfig.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true)";
            var parameter = setConfig.CreateParameter();
            parameter.ParameterName = "tenantId";
            parameter.Value = tenantId.Value.ToString("D");
            setConfig.Parameters.Add(parameter);
            await setConfig.ExecuteScalarAsync();
        }

        await using var update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText =
            "UPDATE gateways.enrollment_token SET consumed_at = now() " +
            "WHERE tenant_id = @tenantId AND token_hash = @tokenHash " +
            "AND consumed_at IS NULL AND revoked_at IS NULL AND expires_at > now()";
        var tenantParam = update.CreateParameter();
        tenantParam.ParameterName = "tenantId";
        tenantParam.Value = tenantId ?? Guid.Empty;
        update.Parameters.Add(tenantParam);
        var hashParam = update.CreateParameter();
        hashParam.ParameterName = "tokenHash";
        hashParam.Value = tokenHash;
        update.Parameters.Add(hashParam);
        var affected = await update.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
        return affected;
    }

    private static async Task<long> ScalarLongAsync(DbConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
