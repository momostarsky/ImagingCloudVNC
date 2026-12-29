using System.Collections.Concurrent;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Xunit;
using Xunit.Abstractions;

namespace CloudVNA.RlsPrimitiveTests;

/// <summary>
/// TC-MT-003–005 原语级拦截器验证：真实 PostgreSQL 16 下通过 TenantContextAccessor 与
/// AddTenantContextEnforcement 覆盖无上下文 fail-closed、连接池 1000 次切换零残留与会话级设置拦截。
/// </summary>
[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class TenantContextPrimitiveTcTests(RlsDatabaseFixture fixture, ITestOutputHelper output)
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private DbContextOptions<CloudVnaDbContext> CreateOptions(
        Action<NpgsqlConnectionStringBuilder>? customize = null) =>
        new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql(
                fixture.BuildConnectionString("cvna_app", customize),
                npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
            .AddTenantContextEnforcement()
            .Options;

    [Fact]
    [Trait("TC", "TC-MT-003")]
    [Trait("Requirement", "CVNA-M0-T04-S03")]
    public async Task TC_MT_003_No_context_interceptor_fails_closed_for_queries_transactions_and_writes()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var options = CreateOptions();
            var accessor = new TenantContextAccessor();
            var attemptedMembershipId = Guid.NewGuid();

            await using (var context = new CloudVnaDbContext(options, accessor))
            {
                Assert.Equal(0, await context.Memberships.CountAsync());
                Assert.Equal(0, await context.RoleAssignments.CountAsync());

                var rawMembershipRows = await context.Database
                    .SqlQueryRaw<long>("SELECT count(*)::bigint AS \"Value\" FROM tenancy.membership")
                    .SingleAsync();
                var rawRoleRows = await context.Database
                    .SqlQueryRaw<long>("SELECT count(*)::bigint AS \"Value\" FROM tenancy.role_assignment")
                    .SingleAsync();
                Assert.Equal(0, rawMembershipRows);
                Assert.Equal(0, rawRoleRows);

                context.Memberships.Add(new Membership(TenantA, attemptedMembershipId, Guid.NewGuid()));
                await Assert.ThrowsAsync<TenantContextMissingException>(() => context.SaveChangesAsync());
            }

            await using (var context = new CloudVnaDbContext(options, accessor))
            {
                var insertError = await Assert.ThrowsAsync<PostgresException>(() =>
                    context.Database.ExecuteSqlRawAsync(
                        "INSERT INTO tenancy.membership(tenant_id, id, user_id, status) VALUES ({0}, {1}, {2}, 'Active')",
                        TenantA,
                        Guid.NewGuid(),
                        Guid.NewGuid()));
                Assert.Equal("42501", insertError.SqlState);
                Assert.Contains("row-level security", insertError.MessageText, StringComparison.OrdinalIgnoreCase);
            }

            await using (var context = new CloudVnaDbContext(options, accessor))
            {
                await Assert.ThrowsAsync<TenantContextMissingException>(() =>
                    context.Database.BeginTransactionAsync());
            }

            Assert.Equal(
                0,
                await fixture.ScalarSuperuserAsync<long>(
                    "SELECT count(*) FROM tenancy.membership WHERE id = @id",
                    ("id", attemptedMembershipId)));
            Assert.Equal(
                2,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
            Assert.Equal(
                2,
                await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.role_assignment"));
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-004")]
    [Trait("Requirement", "CVNA-M0-T04-S03")]
    public async Task TC_MT_004_Interceptor_pool_1000_switches_leave_zero_cross_tenant_residue()
    {
        const int tenantCount = 32;
        const int taskCount = 16;
        const int loopCount = 1000;

        await fixture.RunIsolatedAsync(async () =>
        {
            var tenantIds = Enumerable.Range(0, tenantCount).Select(SyntheticTenantId).ToArray();
            await fixture.SeedTenantBatchAsync(tenantIds);
            var options = CreateOptions(builder =>
            {
                builder.Pooling = true;
                builder.MinPoolSize = 0;
                builder.MaxPoolSize = 4;
                builder.NoResetOnClose = true;
                builder.ApplicationName = "cvna-tc-mt-004-interceptor";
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
                        var accessor = new TenantContextAccessor();
                        while (true)
                        {
                            var loopIndex = Interlocked.Increment(ref nextLoop);
                            if (loopIndex >= loopCount)
                            {
                                break;
                            }

                            var tenantId = tenantIds[Random.Shared.Next(tenantCount)];
                            await using var context = new CloudVnaDbContext(options, accessor);
                            try
                            {
                                await context.Database.OpenConnectionAsync();
                                var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                                backendPids.TryAdd(
                                    await RlsDatabaseFixture.ScalarAsync<int>(connection, "SELECT pg_backend_pid()"),
                                    0);

                                using (accessor.Push(
                                           new UserTenantContext(tenantId, Guid.NewGuid(), Guid.NewGuid(), ["imaging.read"])))
                                {
                                    await using var transaction = await context.Database.BeginTransactionAsync();
                                    var setting = await context.Database
                                        .SqlQueryRaw<string>(
                                            "SELECT current_setting('app.tenant_id', true) AS \"Value\"")
                                        .SingleAsync();
                                    if (setting != tenantId.ToString("D"))
                                    {
                                        failures.Add(
                                            $"loop {loopIndex}: GUC 期望 {tenantId:D}，实际 {setting}");
                                    }

                                    var visible = await context.Memberships.AsNoTracking().ToListAsync();
                                    if (visible.Count == 0)
                                    {
                                        failures.Add($"loop {loopIndex}: 当前租户 {tenantId} 未返回 membership 行");
                                    }

                                    Interlocked.Add(
                                        ref crossTenantRows,
                                        visible.Count(membership => membership.TenantId != tenantId));

                                    var unfiltered = await context.Memberships
                                        .IgnoreQueryFilters()
                                        .AsNoTracking()
                                        .ToListAsync();
                                    Interlocked.Add(
                                        ref crossTenantRows,
                                        unfiltered.Count(membership => membership.TenantId != tenantId));

                                    var crossRaw = await RlsDatabaseFixture.ScalarAsync<long>(
                                        connection,
                                        (NpgsqlTransaction)transaction.GetDbTransaction(),
                                        "SELECT count(*) FROM tenancy.membership WHERE tenant_id <> @tenantId",
                                        ("tenantId", tenantId));
                                    Interlocked.Add(ref crossTenantRows, (int)crossRaw);

                                    context.Memberships.Add(
                                        new Membership(tenantId, Guid.NewGuid(), Guid.NewGuid()));
                                    await context.SaveChangesAsync();
                                    await transaction.CommitAsync();
                                }

                                var settingAfterCommit = await RlsDatabaseFixture.ScalarNullableStringAsync(
                                    connection,
                                    "SELECT current_setting('app.tenant_id', true)");
                                if (!string.IsNullOrEmpty(settingAfterCommit))
                                {
                                    Interlocked.Increment(ref postCommitSettingLeaks);
                                }

                                var remainingRows = await RlsDatabaseFixture.ScalarAsync<long>(
                                    connection,
                                    "SELECT count(*) FROM tenancy.membership");
                                var remainingEfRows = await context.Memberships
                                    .IgnoreQueryFilters()
                                    .AsNoTracking()
                                    .CountAsync();
                                if (remainingRows != 0 || remainingEfRows != 0)
                                {
                                    Interlocked.Add(
                                        ref postCommitVisibleRows,
                                        (int)(remainingRows + remainingEfRows));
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

                output.WriteLine(
                    $"TC-MT-004 interceptor metrics: loops={completedLoops}, " +
                    $"distinctBackendPids={backendPids.Count}, crossTenantRows={crossTenantRows}, " +
                    $"settingLeaks={postCommitSettingLeaks}, postCommitVisibleRows={postCommitVisibleRows}, " +
                    $"failures={failures.Count}");

                Assert.Empty(failures);
                Assert.Equal(loopCount, completedLoops);
                Assert.Equal(0, crossTenantRows);
                Assert.Equal(0, postCommitSettingLeaks);
                Assert.Equal(0, postCommitVisibleRows);
                Assert.InRange(backendPids.Count, 1, 4);
                Assert.Equal(
                    tenantCount + loopCount,
                    await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.membership"));
                Assert.Equal(
                    tenantCount,
                    await fixture.ScalarSuperuserAsync<long>("SELECT count(*) FROM tenancy.role_assignment"));
                Assert.Equal(
                    tenantCount,
                    await fixture.ScalarSuperuserAsync<long>(
                        "SELECT count(DISTINCT tenant_id) FROM tenancy.membership"));
            }
            finally
            {
                NpgsqlConnection.ClearAllPools();
            }
        });
    }

    [Fact]
    [Trait("TC", "TC-MT-005")]
    [Trait("Requirement", "CVNA-M0-T04-S03")]
    public async Task TC_MT_005_Interceptor_blocks_session_setting_and_pool_reuse_has_zero_leak()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var (membershipA, _) = await fixture.SeedTenantAsync(TenantA);
            await fixture.SeedTenantAsync(TenantB);
            var options = CreateOptions(builder =>
            {
                builder.Pooling = true;
                builder.MinPoolSize = 0;
                builder.MaxPoolSize = 1;
                builder.NoResetOnClose = true;
                builder.ApplicationName = "cvna-tc-mt-005-interceptor";
            });
            var accessor = new TenantContextAccessor();
            var tenantAId = TenantA.ToString("D");
            NpgsqlConnection.ClearAllPools();

            try
            {
                int firstBackendPid;
                await using (var context = new CloudVnaDbContext(options, accessor))
                {
                    await context.Database.OpenConnectionAsync();
                    var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                    firstBackendPid = await RlsDatabaseFixture.ScalarAsync<int>(
                        connection, "SELECT pg_backend_pid()");

                    using (accessor.Push(
                               new UserTenantContext(TenantA, Guid.NewGuid(), membershipA, ["imaging.read"])))
                    {
                        var setSql = "SET app.tenant_id = '" + tenantAId + "'";
                        var sessionSet = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                            context.Database.ExecuteSqlRawAsync(setSql));
                        Assert.Equal(TenantRlsCommandInterceptor.ViolationMessage, sessionSet.Message);

                        var explicitSessionSql = "SET SESSION app.tenant_id = '" + tenantAId + "'";
                        var explicitSessionSet = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                            context.Database.ExecuteSqlRawAsync(explicitSessionSql));
                        Assert.Equal(TenantRlsCommandInterceptor.ViolationMessage, explicitSessionSet.Message);

                        var sessionFunctionSql =
                            "SELECT set_config('app.tenant_id', '" + tenantAId + "', false) AS \"Value\"";
                        var sessionFunction = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                            context.Database.SqlQueryRaw<string>(sessionFunctionSql).ToListAsync());
                        Assert.Equal(TenantRlsCommandInterceptor.ViolationMessage, sessionFunction.Message);

                        await using (var transaction = await context.Database.BeginTransactionAsync())
                        {
                            var setting = await context.Database
                                .SqlQueryRaw<string>(
                                    "SELECT current_setting('app.tenant_id', true) AS \"Value\"")
                                .SingleAsync();
                            Assert.Equal(tenantAId, setting);
                            var localSql = "SET LOCAL app.tenant_id = '" + tenantAId + "'";
                            await context.Database.ExecuteSqlRawAsync(localSql);
                            await transaction.CommitAsync();
                        }
                    }

                    Assert.True(string.IsNullOrEmpty(
                        await RlsDatabaseFixture.ScalarNullableStringAsync(
                            connection,
                            "SELECT current_setting('app.tenant_id', true)")));
                    Assert.Equal(
                        0,
                        await RlsDatabaseFixture.ScalarAsync<long>(
                            connection,
                            "SELECT count(*) FROM tenancy.membership"));
                    Assert.Equal(0, await context.Memberships.IgnoreQueryFilters().AsNoTracking().CountAsync());
                    await context.Database.CloseConnectionAsync();
                }

                await using (var context = new CloudVnaDbContext(options, accessor))
                {
                    await context.Database.OpenConnectionAsync();
                    var connection = (NpgsqlConnection)context.Database.GetDbConnection();
                    Assert.Equal(
                        firstBackendPid,
                        await RlsDatabaseFixture.ScalarAsync<int>(connection, "SELECT pg_backend_pid()"));

                    using (accessor.Push(
                               new UserTenantContext(TenantB, Guid.NewGuid(), Guid.NewGuid(), ["imaging.read"])))
                    {
                        await using var transaction = await context.Database.BeginTransactionAsync();
                        var visible = await context.Memberships.AsNoTracking().ToListAsync();
                        Assert.NotEmpty(visible);
                        Assert.All(visible, membership => Assert.Equal(TenantB, membership.TenantId));
                        Assert.DoesNotContain(visible, membership => membership.Id == membershipA);
                        await transaction.CommitAsync();
                    }

                    Assert.Equal(0, await context.Memberships.AsNoTracking().CountAsync());
                    await context.Database.CloseConnectionAsync();
                }
            }
            finally
            {
                NpgsqlConnection.ClearAllPools();
            }
        });
    }

    private static Guid SyntheticTenantId(int index) =>
        Guid.Parse($"00000000-0000-0000-0000-{index + 1:D12}");
}
