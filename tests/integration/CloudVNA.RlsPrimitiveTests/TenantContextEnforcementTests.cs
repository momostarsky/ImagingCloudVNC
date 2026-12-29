using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Tenancy;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CloudVNA.RlsPrimitiveTests;

public sealed class TenantContextEnforcementTests
{
    private static readonly Guid TenantA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid UserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid MembershipA = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public void HttpResolver_RejectsForgedHeaderTenant_WhenMembershipDoesNotMatch()
    {
        var request = new HttpTenantRequest(
            new AuthenticatedUser(UserId),
            new Dictionary<string, string> { ["x-tenant-id"] = TenantB.ToString() });
        var memberships = new[] { new ActiveMembership(TenantA, MembershipA, UserId, ["imaging.read"]) };

        var error = Assert.Throws<TenantContextResolutionException>(() =>
            new HttpTenantContextResolver().Resolve(request, memberships));
        Assert.Contains("不匹配", error.Message);
    }

    [Fact]
    public void HttpResolver_RejectsForgedBodyTenant_AndConflictingCandidates()
    {
        var memberships = new[] { new ActiveMembership(TenantA, MembershipA, UserId, ["imaging.read"]) };
        var forgedBody = new HttpTenantRequest(new AuthenticatedUser(UserId), new Dictionary<string, string>(), TenantB.ToString());
        Assert.Throws<TenantContextResolutionException>(() => new HttpTenantContextResolver().Resolve(forgedBody, memberships));

        var conflicting = new HttpTenantRequest(
            new AuthenticatedUser(UserId),
            new Dictionary<string, string> { ["X-Tenant-Id"] = TenantA.ToString() },
            TenantB.ToString());
        Assert.Throws<TenantContextResolutionException>(() => new HttpTenantContextResolver().Resolve(conflicting, memberships));
    }

    [Fact]
    public void HttpResolver_UsesVerifiedMembership_AndRejectsAmbiguity()
    {
        var resolver = new HttpTenantContextResolver();
        var memberships = new[] { new ActiveMembership(TenantA, MembershipA, UserId, ["imaging.read"]) };
        var single = resolver.Resolve(new HttpTenantRequest(new AuthenticatedUser(UserId), new Dictionary<string, string>()), memberships);
        Assert.Equal(TenantA, single.TenantId);
        Assert.Equal(MembershipA, single.MembershipId);
        Assert.Equal(TenantContextKind.User, single.Kind);

        var matched = resolver.Resolve(
            new HttpTenantRequest(new AuthenticatedUser(UserId), new Dictionary<string, string> { ["X-Tenant-Id"] = TenantA.ToString() }),
            memberships);
        Assert.Equal(TenantA, matched.TenantId);

        var ambiguous = new[]
        {
            new ActiveMembership(TenantA, MembershipA, UserId, ["imaging.read"]),
            new ActiveMembership(TenantB, Guid.NewGuid(), UserId, ["imaging.read"]),
        };
        Assert.Throws<TenantContextResolutionException>(() =>
            resolver.Resolve(new HttpTenantRequest(new AuthenticatedUser(UserId), new Dictionary<string, string>()), ambiguous));
    }

    [Fact]
    public void WorkerResolver_RequiresPersistedTenant_AndBuildsSystemIdentity()
    {
        var resolved = WorkerTenantContextResolver.Resolve(new PersistedWorkerJob(TenantA, Guid.NewGuid()));
        Assert.Equal(TenantA, resolved.TenantId);
        Assert.Equal(TenantContextKind.System, resolved.Kind);
        Assert.Equal(TenantPrincipalTypes.SystemJob, resolved.PrincipalType);
        Assert.Null(resolved.UserId);

        Assert.Throws<TenantContextResolutionException>(() =>
            WorkerTenantContextResolver.Resolve(new PersistedWorkerJob(Guid.Empty)));
    }

    [Fact]
    public async Task PlatformResolver_RequiresApproval_AndRejectsSelfApproval()
    {
        var request = new PlatformApprovalRequest(
            TenantA, UserId, "ticket-001", Guid.NewGuid(), "maintenance", ["platform.ops"]);
        var approved = new PlatformTenantContextResolver(new FixedPlatformApprovalVerifier(true));
        var resolved = await approved.ResolveAsync(request);
        Assert.Equal(TenantContextKind.Platform, resolved.Kind);
        Assert.Equal("ticket-001", resolved.ApprovalTicketId);

        var denied = new PlatformTenantContextResolver(new FixedPlatformApprovalVerifier(false));
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => denied.ResolveAsync(request));

        var selfApproval = request with { ApproverUserId = UserId };
        await Assert.ThrowsAsync<TenantContextResolutionException>(() => approved.ResolveAsync(selfApproval));
    }

    [Fact]
    public void Accessor_MissingContextIsFailClosed_AndScopesRestorePrevious()
    {
        var accessor = new TenantContextAccessor();
        Assert.Null(accessor.Current);
        Assert.Throws<TenantContextMissingException>(() => accessor.RequireCurrent());

        var tenantA = new UserTenantContext(TenantA, UserId, MembershipA, ["imaging.read"]);
        var tenantB = new UserTenantContext(TenantB, UserId, Guid.NewGuid(), ["imaging.read"]);
        using (accessor.Push(tenantA))
        {
            Assert.Equal(TenantA, accessor.RequireCurrent().TenantId);
            using (accessor.Push(tenantB))
            {
                Assert.Equal(TenantB, accessor.RequireCurrent().TenantId);
            }
            Assert.Equal(TenantA, accessor.RequireCurrent().TenantId);
        }
        Assert.Null(accessor.Current);
        Assert.Throws<TenantContextMissingException>(() => accessor.RequireCurrent());
    }

    [Fact]
    public async Task SaveChanges_MissingContextOrMismatchedTenant_IsRejectedBeforeDatabaseAccess()
    {
        var options = new DbContextOptionsBuilder<CloudVnaDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=unused;Pooling=false;Timeout=1")
            .AddTenantContextEnforcement()
            .Options;
        var accessor = new TenantContextAccessor();
        await using var context = new CloudVnaDbContext(options, accessor);
        context.Memberships.Add(new Membership(TenantA, MembershipA, UserId));
        await Assert.ThrowsAsync<TenantContextMissingException>(() => context.SaveChangesAsync());

        var mismatched = new Membership(TenantB, Guid.NewGuid(), UserId);
        using (accessor.Push(new UserTenantContext(TenantA, UserId, MembershipA, ["imaging.read"])))
        {
            await using var scopedContext = new CloudVnaDbContext(options, accessor);
            scopedContext.Memberships.Add(mismatched);
            await Assert.ThrowsAsync<TenantContextViolationException>(() => scopedContext.SaveChangesAsync());
        }
    }

    private sealed class FixedPlatformApprovalVerifier(bool result) : IPlatformApprovalVerifier
    {
        public Task<bool> IsApprovedAsync(PlatformApprovalRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(result);
    }
}
