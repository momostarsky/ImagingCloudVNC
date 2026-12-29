using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CloudVNA.RlsPrimitiveTests;

[Collection(RlsPrimitiveTestCollection.Name)]
public sealed class TenantContextRlsIntegrationTests(RlsDatabaseFixture fixture)
{
    [Fact]
    [Trait("Requirement", "CVNA-M0-T04-S02")]
    public async Task SaveChanges_AutoTransactionAndQueryFilter_AreBackedByRlsAndFailClosed()
    {
        await fixture.RunIsolatedAsync(async () =>
        {
            var options = new DbContextOptionsBuilder<CloudVnaDbContext>()
                .UseNpgsql(
                    fixture.BuildConnectionString("cvna_app"),
                    npgsql => npgsql.SetPostgresVersion(new Version(16, 0)))
                .AddTenantContextEnforcement()
                .Options;
            var accessor = new TenantContextAccessor();
            var tenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
            var tenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
            var userId = Guid.Parse("33333333-3333-3333-3333-333333333333");
            var membershipId = Guid.Parse("44444444-4444-4444-4444-444444444444");
            await fixture.ExecuteSuperuserAsync(
                "INSERT INTO tenancy.tenant(id, status, country, time_zone) VALUES (@tenantId, 'Active', 'US', 'UTC')",
                ("tenantId", tenantA));

            using (accessor.Push(new UserTenantContext(tenantA, userId, membershipId, ["imaging.read"])))
            {
                await using var context = new CloudVnaDbContext(options, accessor);
                context.Memberships.Add(new Membership(tenantA, membershipId, userId));
                await context.SaveChangesAsync();
            }

            using (accessor.Push(new UserTenantContext(tenantA, userId, membershipId, ["imaging.read"])))
            {
                await using var context = new CloudVnaDbContext(options, accessor);
                await using var transaction = await context.Database.BeginTransactionAsync();
                var setting = await context.Database.SqlQueryRaw<string>("SELECT current_setting('app.tenant_id', true) AS \"Value\"").SingleAsync();
                Assert.Equal(tenantA.ToString("D"), setting);
                Assert.Equal(1, await context.Memberships.CountAsync());
                await transaction.CommitAsync();
            }

            using (accessor.Push(new UserTenantContext(tenantB, userId, Guid.NewGuid(), ["imaging.read"])))
            {
                await using var context = new CloudVnaDbContext(options, accessor);
                await using var transaction = await context.Database.BeginTransactionAsync();
                Assert.Equal(0, await context.Memberships.CountAsync());
                await transaction.CommitAsync();
            }

            await using (var context = new CloudVnaDbContext(options, accessor))
            {
                Assert.Equal(0, await context.Memberships.CountAsync());
                await Assert.ThrowsAsync<TenantContextMissingException>(() => context.Database.BeginTransactionAsync());
                var error = await Assert.ThrowsAsync<TenantContextMissingException>(() =>
                {
                    context.Memberships.Add(new Membership(tenantA, Guid.NewGuid(), userId));
                    return context.SaveChangesAsync();
                });
                Assert.NotEmpty(error.Message);
            }
        });
    }
}
