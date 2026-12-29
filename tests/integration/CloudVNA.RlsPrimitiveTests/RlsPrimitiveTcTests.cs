using System.Collections.Concurrent;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// TC-MT-001–006 RLS 原语级正/负向测试，运行于真实 PostgreSQL 16 与非 Owner/NOBYPASSRLS 角色。
/// TC-MT-006 在当前子任务仅验证 PG RLS 独立防线；EF 全局查询过滤器与 SaveChanges 拦截器
/// 属 M0-T04-S02，完整双防线复核留待 M0-T04-S03（见证据范围边界声明）。
/// </summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class RlsPrimitiveTcTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly RlsDatabaseFixture _fixture;
    private readonly ITestOutputHelper _output;

    public RlsPrimitiveTcTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    [Fact]
    [Trait("TC", "TC-MT-001")]
    public async Task TC_MT_001_Healthy_runtime_roles_pass_startup_self_check()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            await _fixture.SeedTenantAsync(TenantA);

            foreach (var role in new[] { "cvna_app", "cvna_worker" })
            {
                var result = await _fixture.RunReadinessCheckAsync(role);
                Assert.True(
                    result.IsHealthy,
                    $"{role} 自检应健康，但失败项：{string.Join(" | ", result.Failures)}");
            }

            await using var connection = await _fixture.OpenAsync("cvna_app");
            var privilegedRoleCount = await RlsDatabaseFixture.ScalarAsync<long>(
                connection,
                "SELECT count(*) FROM pg_roles WHERE rolname IN ('cvna_app', 'cvna_worker') AND (rolsuper OR rolbypassrls)");
            Assert.Equal(0, privilegedRoleCount);

            var ownedTableCount = await RlsDatabaseFixture.ScalarAsync<long>(
                connection,
                """
                SELECT count(*)
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                JOIN pg_roles r ON r.oid = c.relowner
                WHERE c.relkind IN ('r', 'p')
                  AND r.rolname IN ('cvna_app', 'cvna_worker')
                  AND n.nspname NOT IN ('pg_catalog', 'information_schema')
                  AND n.nspname NOT LIKE 'pg_toast%'
                """);
            Assert.Equal(0, ownedTableCount);
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-001")]
    public async Task TC_MT_001_Any_violating_role_is_rejected_by_startup_self_check()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            await _fixture.ExecuteSuperuserAsync("CREATE ROLE cvna_tc_super LOGIN SUPERUSER");
            await _fixture.ExecuteSuperuserAsync("CREATE ROLE cvna_tc_bypass LOGIN BYPASSRLS");
            await _fixture.ExecuteSuperuserAsync("CREATE ROLE cvna_tc_createrole LOGIN CREATEROLE");
            await _fixture.ExecuteSuperuserAsync("CREATE ROLE cvna_tc_createdb LOGIN CREATEDB");

            var cases = new (string Role, string ExpectedFailure)[]
            {
                ("cvna_tc_super", "SUPERUSER"),
                ("cvna_tc_bypass", "BYPASSRLS"),
                ("cvna_tc_createrole", "CREATEROLE"),
                ("cvna_tc_createdb", "CREATEDB"),
                ("cvna_tc_missing", "不存在"),
            };

            foreach (var (role, expectedFailure) in cases)
            {
                await using var connection = await _fixture.OpenAsync("cvna_app");
                var result = await RlsReadinessCheck.CheckRolesAsync(connection, new[] { role });
                Assert.False(result.IsHealthy, $"违规角色 {role} 必须被自检拒绝");
                Assert.Contains(result.Failures, failure => failure.Contains(expectedFailure, StringComparison.Ordinal));
            }

            await _fixture.ExecuteSuperuserAsync("CREATE TABLE tenancy.tc_mt_t1_owner_probe (id uuid PRIMARY KEY)");
            await _fixture.ExecuteSuperuserAsync("ALTER TABLE tenancy.tc_mt_t1_owner_probe OWNER TO cvna_app");
            try
            {
                await using var connection = await _fixture.OpenAsync("cvna_app");
                var result = await RlsReadinessCheck.CheckRolesAsync(connection, RlsReadinessCheck.DefaultRuntimeRoles);
                Assert.False(result.IsHealthy, "cvna_app 拥有业务表时自检必须拒绝");
                Assert.Contains(
                    result.Failures,
                    failure => failure.Contains("不得拥有任何业务表", StringComparison.Ordinal)
                        && failure.Contains("tenancy.tc_mt_t1_owner_probe", StringComparison.Ordinal));

                var full = await _fixture.RunReadinessCheckAsync("cvna_app");
                Assert.False(full.IsHealthy);
            }
            finally
            {
                await _fixture.ExecuteSuperuserAsync("DROP TABLE IF EXISTS tenancy.tc_mt_t1_owner_probe");
            }
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-002")]
    public async Task TC_MT_002_All_tenant_tables_enable_force_rls_and_have_complete_policy()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            await _fixture.SeedTenantAsync(TenantA);

            foreach (var role in new[] { "cvna_app", "cvna_worker" })
            {
                await using var connection = await _fixture.OpenAsync(role);
                var result = await RlsReadinessCheck.CheckPoliciesAsync(connection);
                Assert.True(
                    result.IsHealthy,
                    $"{role} 策略自检失败：{string.Join(" | ", result.Failures)}");
            }

            await using var validateConnection = await _fixture.OpenAsync("cvna_app");
            var securedTables = await RlsDatabaseFixture.ScalarAsync<long>(
                validateConnection,
                """
                SELECT count(*)
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'tenancy'
                  AND c.relname IN ('membership', 'role_assignment')
                  AND c.relkind = 'r'
                  AND c.relrowsecurity
                  AND c.relforcerowsecurity
                """);
            Assert.Equal(2, securedTables);

            var completePolicies = await RlsDatabaseFixture.ScalarAsync<long>(
                validateConnection,
                """
                SELECT count(*)
                FROM pg_policies
                WHERE schemaname = 'tenancy'
                  AND tablename IN ('membership', 'role_assignment')
                  AND permissive = 'PERMISSIVE'
                  AND cmd = 'ALL'
                  AND coalesce(qual, '') LIKE '%app.tenant_id%'
                  AND coalesce(with_check, '') LIKE '%app.tenant_id%'
                  AND roles @> ARRAY['cvna_app', 'cvna_worker']::name[]
                """);
            Assert.Equal(2, completePolicies);
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-002")]
    public async Task TC_MT_002_New_tenant_table_drift_is_detected_and_blocks_self_check()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            try
            {
                await _fixture.ExecuteSuperuserAsync(
                    """
                    CREATE TABLE tenancy.tc_mt_t2_no_rls (tenant_id uuid NOT NULL, id uuid NOT NULL);
                    CREATE TABLE tenancy.tc_mt_t2_no_force (tenant_id uuid NOT NULL, id uuid NOT NULL);
                    ALTER TABLE tenancy.tc_mt_t2_no_force ENABLE ROW LEVEL SECURITY;
                    CREATE POLICY tc_mt_t2_no_force_policy ON tenancy.tc_mt_t2_no_force
                        AS PERMISSIVE FOR ALL TO cvna_app, cvna_worker
                        USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                        WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);

                    CREATE TABLE tenancy.tc_mt_t2_no_policy (tenant_id uuid NOT NULL, id uuid NOT NULL);
                    ALTER TABLE tenancy.tc_mt_t2_no_policy ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE tenancy.tc_mt_t2_no_policy FORCE ROW LEVEL SECURITY;

                    CREATE TABLE tenancy.tc_mt_t2_no_with_check (tenant_id uuid NOT NULL, id uuid NOT NULL);
                    ALTER TABLE tenancy.tc_mt_t2_no_with_check ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE tenancy.tc_mt_t2_no_with_check FORCE ROW LEVEL SECURITY;
                    CREATE POLICY tc_mt_t2_no_with_check_policy ON tenancy.tc_mt_t2_no_with_check
                        AS PERMISSIVE FOR ALL TO cvna_app, cvna_worker
                        USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                        WITH CHECK (true);

                    CREATE TABLE tenancy.tc_mt_t2_public_policy (tenant_id uuid NOT NULL, id uuid NOT NULL);
                    ALTER TABLE tenancy.tc_mt_t2_public_policy ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE tenancy.tc_mt_t2_public_policy FORCE ROW LEVEL SECURITY;
                    CREATE POLICY tc_mt_t2_public_policy_policy ON tenancy.tc_mt_t2_public_policy
                        AS PERMISSIVE FOR ALL TO PUBLIC
                        USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
                        WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);

                    CREATE TABLE tenancy.tc_mt_t2_missing_tenant_column (id uuid PRIMARY KEY);
                    """);

                await using var connection = await _fixture.OpenAsync("cvna_app");
                var result = await RlsReadinessCheck.CheckPoliciesAsync(connection);
                Assert.False(result.IsHealthy, "存在漏配策略的新表时自检必须返回非健康并阻断");

                var driftTables = new[]
                {
                    "tenancy.tc_mt_t2_no_rls",
                    "tenancy.tc_mt_t2_no_force",
                    "tenancy.tc_mt_t2_no_policy",
                    "tenancy.tc_mt_t2_no_with_check",
                    "tenancy.tc_mt_t2_public_policy",
                    "tenancy.tc_mt_t2_missing_tenant_column",
                };
                var detectedCount = driftTables.Count(
                    table => result.Failures.Any(failure => failure.Contains(table, StringComparison.Ordinal)));
                Assert.Equal(driftTables.Length, detectedCount);

                Assert.Contains(result.Failures, failure => failure.Contains("未启用 RLS", StringComparison.Ordinal));
                Assert.Contains(result.Failures, failure => failure.Contains("未 FORCE RLS", StringComparison.Ordinal));
                Assert.Contains(result.Failures, failure => failure.Contains("缺少同时限定", StringComparison.Ordinal));
                Assert.Contains(result.Failures, failure => failure.Contains("PUBLIC", StringComparison.Ordinal));
                Assert.Contains(result.Failures, failure => failure.Contains("缺少 tenant_id", StringComparison.Ordinal));
            }
            finally
            {
                foreach (var table in new[]
                         {
                             "tc_mt_t2_no_rls",
                             "tc_mt_t2_no_force",
                             "tc_mt_t2_no_policy",
                             "tc_mt_t2_no_with_check",
                             "tc_mt_t2_public_policy",
                             "tc_mt_t2_missing_tenant_column",
                         })
                {
                    await _fixture.ExecuteSuperuserAsync($"DROP TABLE IF EXISTS tenancy.{table} CASCADE");
                }
            }
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-003")]
    public async Task TC_MT_003_No_context_select_returns_zero_and_insert_is_rejected()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await _fixture.SeedTenantAsync(TenantA);
            await _fixture.SeedTenantAsync(TenantB);

            await using var connection = await _fixture.OpenAsync("cvna_app");
            var setting = await RlsDatabaseFixture.ScalarNullableStringAsync(
                connection,
                "SELECT current_setting('app.tenant_id', true)");
            Assert.True(string.IsNullOrEmpty(setting));

            var membershipRows = await RlsDatabaseFixture.ScalarAsync<long>(
                connection, "SELECT count(*) FROM tenancy.membership");
            var roleRows = await RlsDatabaseFixture.ScalarAsync<long>(
                connection, "SELECT count(*) FROM tenancy.role_assignment");
            Assert.Equal(0, membershipRows);
            Assert.Equal(0, roleRows);

            var attemptedMembershipId = Guid.NewGuid();
            var attemptedUserId = Guid.NewGuid();
            await using (var tx = (NpgsqlTransaction)await connection.BeginTransactionAsync())
            {
                var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                    RlsDatabaseFixture.ExecuteAsync(
                        connection,
                        tx,
                        "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES (@tenantId, @id, @userId, 'Active')",
                        ("tenantId", TenantA),
                        ("id", attemptedMembershipId),
                        ("userId", attemptedUserId)));
                Assert.Equal("42501", exception.SqlState);
                Assert.Contains("row-level security", exception.MessageText, StringComparison.OrdinalIgnoreCase);
                await tx.RollbackAsync();
            }

            var attemptedRoleId = Guid.NewGuid();
            await using (var tx = (NpgsqlTransaction)await connection.BeginTransactionAsync())
            {
                var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                    RlsDatabaseFixture.ExecuteAsync(
                        connection,
                        tx,
                        "INSERT INTO tenancy.role_assignment(tenant_id, id, membership_id, role_code) VALUES (@tenantId, @id, @membershipId, 'Doctor')",
                        ("tenantId", TenantA),
                        ("id", attemptedRoleId),
                        ("membershipId", membershipA)));
                Assert.Equal("42501", exception.SqlState);
                await tx.RollbackAsync();
            }

            Assert.Equal(
                0,
                await _fixture.ScalarSuperuserAsync<long>(
                    "SELECT count(*) FROM tenancy.membership WHERE user_id = @userId",
                    ("userId", attemptedUserId)));
            Assert.Equal(
                0,
                await _fixture.ScalarSuperuserAsync<long>(
                    "SELECT count(*) FROM tenancy.role_assignment WHERE id = @id",
                    ("id", attemptedRoleId)));
            Assert.Equal(
                2,
                await _fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(
                2,
                await _fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.role_assignment"));
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-004")]
    public async Task TC_MT_004_Connection_pool_1000_switches_leave_zero_cross_tenant_residue()
    {
        const int tenantCount = 32;
        const int taskCount = 16;
        const int loopCount = 1000;

        await _fixture.RunIsolatedAsync(async () =>
        {
            var tenantIds = Enumerable.Range(0, tenantCount).Select(SyntheticTenantId).ToArray();
            await _fixture.SeedTenantBatchAsync(tenantIds);

            var options = _fixture.CreateOptions(
                "cvna_app",
                builder =>
                {
                    builder.Pooling = true;
                    builder.MinPoolSize = 0;
                    builder.MaxPoolSize = 4;
                    builder.NoResetOnClose = true;
                    builder.ApplicationName = "cvna-tc-mt-004";
                    Assert.Equal(4, builder.MaxPoolSize);
                });
            NpgsqlConnection.ClearAllPools();

            var nextLoop = -1;
            var completedLoops = 0;
            var crossTenantRows = 0;
            var postCommitSettingLeaks = 0;
            var postCommitVisibleRows = 0;
            var backendPids = new ConcurrentDictionary<int, byte>();
            var failures = new ConcurrentBag<string>();

            try
            {
                var tasks = Enumerable.Range(0, taskCount)
                    .Select(_ => Task.Run(async () =>
                    {
                        await using var context = new CloudVnaDbContext(options);
                        while (true)
                        {
                            var loopIndex = Interlocked.Increment(ref nextLoop);
                            if (loopIndex >= loopCount)
                            {
                                break;
                            }

                            var tenantId = tenantIds[Random.Shared.Next(tenantCount)];
                            try
                            {
                                await context.Database.OpenConnectionAsync();
                                var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                                var backendPid = await RlsDatabaseFixture.ScalarAsync<int>(
                                    connection, "SELECT pg_backend_pid()");
                                backendPids.TryAdd(backendPid, 0);

                                await using (var transaction = await context.Database.BeginTransactionAsync())
                                {
                                    await TenantRlsSession.SetLocalAsync(context, tenantId);
                                    var dbTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();

                                    var visibleMembershipTenants = await RlsDatabaseFixture.QueryGuidsAsync(
                                        connection, dbTransaction, "SELECT tenant_id FROM tenancy.membership");
                                    if (visibleMembershipTenants.Count == 0)
                                    {
                                        failures.Add($"loop {loopIndex}: 当前租户 {tenantId} 未返回任何 membership 行");
                                    }

                                    Interlocked.Add(
                                        ref crossTenantRows,
                                        visibleMembershipTenants.Count(id => id != tenantId));

                                    var visibleRoleTenants = await RlsDatabaseFixture.QueryGuidsAsync(
                                        connection, dbTransaction, "SELECT tenant_id FROM tenancy.role_assignment");
                                    Interlocked.Add(ref crossTenantRows, visibleRoleTenants.Count(id => id != tenantId));

                                    var crossMembershipCount = await RlsDatabaseFixture.ScalarAsync<long>(
                                        connection,
                                        dbTransaction,
                                        "SELECT count(*) FROM tenancy.membership WHERE tenant_id <> @tenantId",
                                        ("tenantId", tenantId));
                                    var crossRoleCount = await RlsDatabaseFixture.ScalarAsync<long>(
                                        connection,
                                        dbTransaction,
                                        "SELECT count(*) FROM tenancy.role_assignment WHERE tenant_id <> @tenantId",
                                        ("tenantId", tenantId));
                                    Interlocked.Add(ref crossTenantRows, (int)(crossMembershipCount + crossRoleCount));

                                    await RlsDatabaseFixture.ExecuteAsync(
                                        connection,
                                        dbTransaction,
                                        "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES (@tenantId, @id, @userId, 'Active')",
                                        ("tenantId", tenantId),
                                        ("id", Guid.NewGuid()),
                                        ("userId", Guid.NewGuid()));

                                    await transaction.CommitAsync();

                                    // 事务提交后仍在同一物理连接上：无 SET LOCAL 的新事务/查询必须无残留上下文
                                    var setting = await RlsDatabaseFixture.ScalarNullableStringAsync(
                                        connection, "SELECT current_setting('app.tenant_id', true)");
                                    if (!string.IsNullOrEmpty(setting))
                                    {
                                        Interlocked.Increment(ref postCommitSettingLeaks);
                                    }

                                    var visibleRows = await RlsDatabaseFixture.ScalarAsync<long>(
                                        connection, "SELECT count(*) FROM tenancy.membership");
                                    if (visibleRows != 0)
                                    {
                                        Interlocked.Add(ref postCommitVisibleRows, (int)visibleRows);
                                    }
                                }

                                await context.Database.CloseConnectionAsync();
                                Interlocked.Increment(ref completedLoops);
                            }
                            catch (Exception exception)
                            {
                                failures.Add(
                                    $"loop {loopIndex} tenant {tenantId}: {exception.GetType().Name}: {exception.Message}");
                                try
                                {
                                    await context.Database.CloseConnectionAsync();
                                }
                                catch
                                {
                                    // 记录原始失败后继续尝试归还连接，避免吞掉首个异常。
                                }
                            }
                        }
                    }))
                    .ToArray();

                await Task.WhenAll(tasks);

                _output.WriteLine(
                    $"TC-MT-004 metrics: loops={completedLoops}, distinctBackendPids={backendPids.Count}, " +
                    $"crossTenantRows={crossTenantRows}, settingLeaks={postCommitSettingLeaks}, " +
                    $"postCommitVisibleRows={postCommitVisibleRows}, failures={failures.Count}");

                Assert.Empty(failures);
                Assert.Equal(loopCount, completedLoops);
                Assert.Equal(0, crossTenantRows);
                Assert.Equal(0, postCommitSettingLeaks);
                Assert.Equal(0, postCommitVisibleRows);
                Assert.InRange(backendPids.Count, 1, 4);

                Assert.Equal(
                    tenantCount + loopCount,
                    await _fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
                Assert.Equal(
                    tenantCount,
                    await _fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.role_assignment"));
                Assert.Equal(
                    tenantCount,
                    await _fixture.ScalarSuperuserAsync<long>("SELECT count(DISTINCT tenant_id) FROM tenancy.membership"));
            }
            finally
            {
                NpgsqlConnection.ClearAllPools();
            }
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-005")]
    public async Task TC_MT_005_Session_level_set_is_blocked_and_next_borrow_has_zero_leak()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await _fixture.SeedTenantAsync(TenantA);
            await _fixture.SeedTenantAsync(TenantB);

            var options = _fixture.CreateOptions(
                "cvna_app",
                builder =>
                {
                    builder.Pooling = true;
                    builder.MinPoolSize = 0;
                    builder.MaxPoolSize = 1;
                    builder.NoResetOnClose = true;
                    builder.ApplicationName = "cvna-tc-mt-005";
                    Assert.Equal(1, builder.MaxPoolSize);
                });
            NpgsqlConnection.ClearAllPools();

            var tenantAId = TenantA.ToString("D");
            int firstBackendPid;
            try
            {
                await using (var context = new CloudVnaDbContext(options))
                {
                    await context.Database.OpenConnectionAsync();
                    var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                    firstBackendPid = await RlsDatabaseFixture.ScalarAsync<int>(
                        connection, "SELECT pg_backend_pid()");

                    var sessionSetSql = "SET app.tenant_id = '" + tenantAId + "'";
                    var setException = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        context.Database.ExecuteSqlRawAsync(sessionSetSql));
                    Assert.Equal(TenantRlsCommandInterceptor.ViolationMessage, setException.Message);

                    var explicitSessionSetSql = "SET SESSION app.tenant_id = '" + tenantAId + "'";
                    var sessionException = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        context.Database.ExecuteSqlRawAsync(explicitSessionSetSql));
                    Assert.Equal(TenantRlsCommandInterceptor.ViolationMessage, sessionException.Message);

                    var sessionFunctionSql =
                        "SELECT set_config('app.tenant_id', '" + tenantAId + "', false) AS \"Value\"";
                    var functionException = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                        context.Database.SqlQueryRaw<string>(sessionFunctionSql).ToListAsync());
                    Assert.Equal(TenantRlsCommandInterceptor.ViolationMessage, functionException.Message);

                    await using (var transaction = await context.Database.BeginTransactionAsync())
                    {
                        var localSetSql = "SET LOCAL app.tenant_id = '" + tenantAId + "'";
                        await context.Database.ExecuteSqlRawAsync(localSetSql);
                        var current = await context.Database.SqlQueryRaw<string>(
                                "SELECT current_setting('app.tenant_id', true) AS \"Value\"")
                            .ToListAsync();
                        Assert.Equal(tenantAId, Assert.Single(current));
                        await transaction.CommitAsync();
                    }

                    await context.Database.CloseConnectionAsync();
                }

                await using (var context = new CloudVnaDbContext(options))
                {
                    await context.Database.OpenConnectionAsync();
                    var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                    var secondBackendPid = await RlsDatabaseFixture.ScalarAsync<int>(
                        connection, "SELECT pg_backend_pid()");
                    Assert.Equal(firstBackendPid, secondBackendPid);

                    var setting = await RlsDatabaseFixture.ScalarNullableStringAsync(
                        connection, "SELECT current_setting('app.tenant_id', true)");
                    Assert.True(string.IsNullOrEmpty(setting));

                    var rowsWithoutContext = await RlsDatabaseFixture.ScalarAsync<long>(
                        connection, "SELECT count(*) FROM tenancy.membership");
                    Assert.Equal(0, rowsWithoutContext);

                    await using (var transaction = await context.Database.BeginTransactionAsync())
                    {
                        await TenantRlsSession.SetLocalAsync(context, TenantB);
                        var visible = await context.Memberships.AsNoTracking().ToListAsync();
                        Assert.NotEmpty(visible);
                        Assert.All(visible, membership => Assert.Equal(TenantB, membership.TenantId));
                        Assert.DoesNotContain(visible, membership => membership.Id == membershipA);
                        await transaction.CommitAsync();
                    }

                    await context.Database.CloseConnectionAsync();
                }
            }
            finally
            {
                NpgsqlConnection.ClearAllPools();
            }
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-005")]
    public void TC_MT_005_Source_scan_rejects_non_local_session_setting()
    {
        var findings = SessionGucSourceScanner.ScanRepositorySources();
        Assert.Empty(findings);

        Assert.True(SessionGucSourceScanner.ContainsViolation("SET app.tenant_id = '11111111-1111-1111-1111-111111111111';"));
        Assert.True(SessionGucSourceScanner.ContainsViolation("SET SESSION app.tenant_id = '11111111-1111-1111-1111-111111111111';"));
        Assert.True(SessionGucSourceScanner.ContainsViolation("SELECT set_config('app.tenant_id', '11111111-1111-1111-1111-111111111111', false);"));
        Assert.False(SessionGucSourceScanner.ContainsViolation("SET LOCAL app.tenant_id = '11111111-1111-1111-1111-111111111111';"));
        Assert.False(SessionGucSourceScanner.ContainsViolation("SELECT set_config('app.tenant_id', '11111111-1111-1111-1111-111111111111', true);"));
        Assert.False(SessionGucSourceScanner.ContainsViolation("RESET app.tenant_id;"));
    }

    [Fact]
    [Trait("TC", "TC-MT-006")]
    public async Task TC_MT_006_Rls_blocks_cross_tenant_with_normal_ef_raw_sql_and_ignore_query_filters()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            await _fixture.SeedTenantAsync(TenantA);
            var (membershipB, _) = await _fixture.SeedTenantAsync(TenantB);
            var options = _fixture.CreateOptions("cvna_app");

            await using (var context = new CloudVnaDbContext(options))
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                await TenantRlsSession.SetLocalAsync(context, TenantA);
                var memberships = await context.Memberships.AsNoTracking().ToListAsync();
                Assert.NotEmpty(memberships);
                Assert.All(memberships, membership => Assert.Equal(TenantA, membership.TenantId));
                Assert.DoesNotContain(memberships, membership => membership.Id == membershipB);

                var roleAssignments = await context.RoleAssignments.AsNoTracking().ToListAsync();
                Assert.NotEmpty(roleAssignments);
                Assert.All(roleAssignments, assignment => Assert.Equal(TenantA, assignment.TenantId));
                await transaction.RollbackAsync();
            }

            await using (var context = new CloudVnaDbContext(options))
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                await TenantRlsSession.SetLocalAsync(context, TenantA);
                var ignored = await context.Memberships.IgnoreQueryFilters().AsNoTracking().ToListAsync();
                Assert.NotEmpty(ignored);
                Assert.All(ignored, membership => Assert.Equal(TenantA, membership.TenantId));
                Assert.DoesNotContain(ignored, membership => membership.Id == membershipB);
                await transaction.RollbackAsync();
            }

            await using (var context = new CloudVnaDbContext(options))
            {
                await context.Database.OpenConnectionAsync();
                var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                await using (var transaction = await context.Database.BeginTransactionAsync())
                {
                    await TenantRlsSession.SetLocalAsync(context, TenantA);
                    var dbTransaction = (NpgsqlTransaction)transaction.GetDbTransaction();

                    var crossCount = await RlsDatabaseFixture.ScalarAsync<long>(
                        connection,
                        dbTransaction,
                        "SELECT count(*) FROM tenancy.membership WHERE tenant_id = @tenantB",
                        ("tenantB", TenantB));
                    Assert.Equal(0, crossCount);

                    var visibleTenantIds = await RlsDatabaseFixture.QueryGuidsAsync(
                        connection, dbTransaction, "SELECT tenant_id FROM tenancy.membership");
                    Assert.NotEmpty(visibleTenantIds);
                    Assert.All(visibleTenantIds, tenantId => Assert.Equal(TenantA, tenantId));

                    var insertException = await Assert.ThrowsAsync<PostgresException>(() =>
                        RlsDatabaseFixture.ExecuteAsync(
                            connection,
                            dbTransaction,
                            "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES (@tenantId, @id, @userId, 'Active')",
                            ("tenantId", TenantB),
                            ("id", Guid.NewGuid()),
                            ("userId", Guid.NewGuid())));
                    Assert.Equal("42501", insertException.SqlState);
                    await transaction.RollbackAsync();
                }

                await context.Database.CloseConnectionAsync();
            }

            Assert.Equal(
                1,
                await _fixture.ScalarSuperuserAsync<long>(
                    "SELECT count(*) FROM tenancy.membership WHERE tenant_id = @tenantId",
                    ("tenantId", TenantB)));
            Assert.Equal(
                1,
                await _fixture.ScalarSuperuserAsync<long>(
                    "SELECT count(*) FROM tenancy.membership WHERE tenant_id = @tenantId",
                    ("tenantId", TenantA)));
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-006")]
    public async Task TC_MT_006_Rls_rejects_cross_tenant_modification_of_tenant_id()
    {
        await _fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await _fixture.SeedTenantAsync(TenantA);
            await _fixture.SeedTenantAsync(TenantB);
            var options = _fixture.CreateOptions("cvna_app");

            await using (var context = new CloudVnaDbContext(options))
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                await TenantRlsSession.SetLocalAsync(context, TenantA);
                var exception = await Assert.ThrowsAsync<PostgresException>(() =>
                    context.Memberships
                        .Where(membership => membership.Id == membershipA)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(membership => membership.TenantId, TenantB)));
                Assert.Equal("42501", exception.SqlState);
                Assert.Contains("row-level security", exception.MessageText, StringComparison.OrdinalIgnoreCase);
                await transaction.RollbackAsync();
            }

            await using (var context = new CloudVnaDbContext(options))
            await using (var transaction = await context.Database.BeginTransactionAsync())
            {
                await TenantRlsSession.SetLocalAsync(context, TenantA);
                var entity = await context.Memberships.SingleAsync(membership => membership.Id == membershipA);
                var keyException = Assert.Throws<InvalidOperationException>(() =>
                {
                    context.Entry(entity).Property("TenantId").CurrentValue = TenantB;
                });
                Assert.Contains("part of a key", keyException.Message, StringComparison.OrdinalIgnoreCase);
                await transaction.RollbackAsync();
            }

            var actualTenantId = await _fixture.ScalarSuperuserAsync<Guid>(
                "SELECT tenant_id FROM tenancy.membership WHERE id = @id",
                ("id", membershipA));
            Assert.Equal(TenantA, actualTenantId);
        });
    }

    private static Guid SyntheticTenantId(int index) =>
        Guid.Parse($"00000000-0000-0000-0000-{index + 1:D12}");
}
