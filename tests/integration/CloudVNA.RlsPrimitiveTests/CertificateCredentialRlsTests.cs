using System.Data.Common;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>CVNA-M2-T06-S02/S03：identity.certificate_credential RLS 隔离、Gateway 外键与唯一约束。</summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class CertificateCredentialRlsTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly Guid GatewayA = Guid.Parse("aaaaaaaa-1111-4111-8111-111111111111");
    private static readonly Guid GatewayB = Guid.Parse("bbbbbbbb-2222-4222-8222-222222222222");

    [Fact]
    [Trait("Requirement", "CVNA-M2-T06-S02")]
    public async Task Certificate_credential_table_enforces_rls_and_never_contains_private_key_columns()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var (certA, fingerprintA) = CreateSelfSignedCertificate();
            var (certB, fingerprintB) = CreateSelfSignedCertificate();
            await fixture.ExecuteSuperuserAsync(
                "INSERT INTO gateways.gateway(tenant_id, id, name, status, registered_at, updated_at) VALUES " +
                "(@tenantA, @gwA, 'GW-A', 'Active', now(), now()), (@tenantB, @gwB, 'GW-B', 'Active', now(), now());",
                ("tenantA", TenantA), ("gwA", GatewayA), ("tenantB", TenantB), ("gwB", GatewayB));
            await fixture.ExecuteSuperuserAsync(
                "INSERT INTO identity.certificate_credential(" +
                "tenant_id, id, gateway_id, certificate_der, der_sha256, serial_number, issuer_dn, subject_dn, not_before, not_after, status, created_at) VALUES " +
                "(@tenantA, @credA, @gwA, @certA, @fpA, '0a1b', 'CN=Root', 'CN=GW-A', now() - interval '1 minute', now() + interval '30 days', 'PendingActivation', now()), " +
                "(@tenantB, @credB, @gwB, @certB, @fpB, '0c2d', 'CN=Root', 'CN=GW-B', now() - interval '1 minute', now() + interval '30 days', 'PendingActivation', now());",
                ("tenantA", TenantA), ("credA", Guid.NewGuid()), ("gwA", GatewayA), ("certA", certA), ("fpA", fingerprintA),
                ("tenantB", TenantB), ("credB", Guid.NewGuid()), ("gwB", GatewayB), ("certB", certB), ("fpB", fingerprintB));

            await using (var raw = await fixture.OpenAsync("postgres"))
            {
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace " +
                    "WHERE n.nspname='identity' AND c.relname='certificate_credential' AND c.relrowsecurity AND c.relforcerowsecurity"));
                Assert.Equal(1, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_policies WHERE schemaname='identity' AND tablename='certificate_credential' " +
                    "AND policyname='tenant_isolation_policy' AND qual LIKE '%app.tenant_id%' AND with_check LIKE '%app.tenant_id%'"));
                Assert.Equal(2, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM pg_constraint WHERE conname IN ('fk_certificate_credential_gateway','fk_certificate_credential_supersedes')"));
                Assert.Equal(0, await ScalarLongAsync(raw,
                    "SELECT count(*) FROM information_schema.columns WHERE table_schema='identity' AND table_name='certificate_credential' " +
                    "AND (column_name ILIKE '%private%' OR column_name ILIKE '%secret%' OR column_name ILIKE '%key_pem%')"));
                var readiness = await CloudVNA.Infrastructure.Persistence.Rls.RlsReadinessCheck.EvaluateAsync(raw);
                Assert.True(readiness.IsHealthy, string.Join(" | ", readiness.Failures));
            }

            await using (var app = await fixture.OpenAsync("cvna_app"))
            {
                Assert.Equal(0, await ScalarLongAsync(app, "SELECT count(*) FROM identity.certificate_credential"));
                await using var tx = await app.BeginTransactionAsync();
                await using (var setConfig = app.CreateCommand())
                {
                    setConfig.Transaction = tx;
                    setConfig.CommandText = "SELECT set_config('app.tenant_id', @tenantId, true)";
                    var p = setConfig.CreateParameter();
                    p.ParameterName = "tenantId";
                    p.Value = TenantA.ToString("D");
                    setConfig.Parameters.Add(p);
                    await setConfig.ExecuteScalarAsync();
                }

                Assert.Equal(1, await ScalarLongAsync(app, "SELECT count(*) FROM identity.certificate_credential", tx));
                Assert.Equal(0, await ScalarLongAsync(app,
                    $"SELECT count(*) FROM identity.certificate_credential WHERE tenant_id = '{TenantB:D}'", tx));
                await using var crossCommand = app.CreateCommand();
                crossCommand.Transaction = tx;
                crossCommand.CommandText =
                    "INSERT INTO identity.certificate_credential(" +
                    "tenant_id, id, gateway_id, certificate_der, der_sha256, serial_number, issuer_dn, subject_dn, not_before, not_after, status, created_at) VALUES " +
                    $"('{TenantB:D}', '{Guid.NewGuid()}', '{GatewayB:D}', '\\x30', '{new string('f', 64)}', 'ffff', 'CN=R', 'CN=B', now(), now() + interval '1 day', 'PendingActivation', now())";
                var crossTenant = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => crossCommand.ExecuteNonQueryAsync());
                Assert.Equal("42501", crossTenant.SqlState);
                await tx.CommitAsync();
            }

            output.WriteLine("T06_CREDENTIAL_RLS=PASS rls_forced_tables=1 policies=1 fk_constraints=2 private_key_columns=0 cross_tenant_writes_denied=1");
        });
    }

    private static (byte[] Der, string Fingerprint) CreateSelfSignedCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=test-cert", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(30));
        var der = cert.Export(X509ContentType.Cert);
        return (der, Convert.ToHexString(SHA256.HashData(der)).ToLowerInvariant());
    }

    private static async Task<long> ScalarLongAsync(DbConnection connection, string sql, DbTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}
