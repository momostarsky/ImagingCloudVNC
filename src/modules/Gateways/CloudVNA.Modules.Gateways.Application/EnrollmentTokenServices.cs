using System.Security.Cryptography;
using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Gateways.Domain;

namespace CloudVNA.Modules.Gateways.Application;

public enum EnrollmentConsumeStatus
{
    Consumed,
    NotFound,
    Expired,
    AlreadyConsumed,
    Revoked,
}

public sealed record EnrollmentConsumeResult(EnrollmentConsumeStatus Status, EnrollmentToken? Token)
{
    public bool Succeeded => Status == EnrollmentConsumeStatus.Consumed;
}

public sealed record IssuedEnrollmentToken(
    string PlaintextToken,
    Guid TokenId,
    Guid TenantId,
    Guid GatewayId,
    string TokenHash,
    DateTimeOffset ExpiresAt);

public interface IEnrollmentTokenStore
{
    Task AddAsync(EnrollmentToken token, CancellationToken cancellationToken = default);

    Task<EnrollmentToken?> FindByHashAsync(Guid tenantId, string tokenHash, CancellationToken cancellationToken = default);

    Task<EnrollmentToken?> FindAsync(Guid tenantId, Guid tokenId, CancellationToken cancellationToken = default);

    Task<bool> RevokeAsync(Guid tenantId, Guid tokenId, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>单条原子条件更新消费令牌；并发调用最多一个返回 Consumed。</summary>
    Task<EnrollmentConsumeResult> TryConsumeAtomicAsync(
        Guid tenantId,
        string tokenHash,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);
}

/// <summary>内存原子实现（单元测试/本地等价）；生产由 CloudVNA.Infrastructure 的 EF 实现替换。</summary>
public sealed class InMemoryEnrollmentTokenStore : IEnrollmentTokenStore
{
    private readonly Dictionary<(Guid TenantId, Guid Id), EnrollmentToken> _tokens = [];
    private readonly object _gate = new();

    public Task AddAsync(EnrollmentToken token, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_tokens.TryAdd((token.TenantId, token.Id), token))
                throw new InvalidOperationException("EnrollmentToken 已存在。");
        }

        return Task.CompletedTask;
    }

    public Task<EnrollmentToken?> FindByHashAsync(Guid tenantId, string tokenHash, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var token = _tokens.Values.SingleOrDefault(t => t.TenantId == tenantId && t.TokenHash == tokenHash);
            return Task.FromResult(token);
        }
    }

    public Task<EnrollmentToken?> FindAsync(Guid tenantId, Guid tokenId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _tokens.TryGetValue((tenantId, tokenId), out var token);
            return Task.FromResult(token);
        }
    }

    public Task<bool> RevokeAsync(Guid tenantId, Guid tokenId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!_tokens.TryGetValue((tenantId, tokenId), out var existing) || existing.IsConsumed)
                return Task.FromResult(false);
            var revoked = new EnrollmentToken(
                existing.TenantId, existing.Id, existing.GatewayId, existing.TokenHash, existing.Purpose, existing.CreatedAt, existing.ExpiresAt);
            // 通过新实例表达吊销状态（无 setter），保留原哈希与租户。
            _tokens[(tenantId, tokenId)] = revoked.WithRevokedAt(now);
            return Task.FromResult(true);
        }
    }

    public Task<EnrollmentConsumeResult> TryConsumeAtomicAsync(
        Guid tenantId,
        string tokenHash,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var existing = _tokens.Values.SingleOrDefault(t => t.TenantId == tenantId && t.TokenHash == tokenHash);
            if (existing is null)
                return Task.FromResult(new EnrollmentConsumeResult(EnrollmentConsumeStatus.NotFound, null));
            if (existing.IsRevoked)
                return Task.FromResult(new EnrollmentConsumeResult(EnrollmentConsumeStatus.Revoked, existing));
            if (existing.IsConsumed)
                return Task.FromResult(new EnrollmentConsumeResult(EnrollmentConsumeStatus.AlreadyConsumed, existing));
            if (existing.IsExpired(now))
                return Task.FromResult(new EnrollmentConsumeResult(EnrollmentConsumeStatus.Expired, existing));
            var consumed = existing.WithConsumedAt(now);
            _tokens[(tenantId, existing.Id)] = consumed;
            return Task.FromResult(new EnrollmentConsumeResult(EnrollmentConsumeStatus.Consumed, consumed));
        }
    }
}

public sealed class EnrollmentTokenService
{
    private readonly IEnrollmentTokenStore _store;
    private readonly IGatewayStore _gatewayStore;
    private readonly TimeProvider _timeProvider;

    public EnrollmentTokenService(IEnrollmentTokenStore store, IGatewayStore gatewayStore, TimeProvider? timeProvider = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _gatewayStore = gatewayStore ?? throw new ArgumentNullException(nameof(gatewayStore));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<IssuedEnrollmentToken> IssueAsync(
        ITenantContext context,
        Guid gatewayId,
        TimeSpan lifetime,
        string purpose = "machine-enrollment",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ManagePermission);
        if (context.TenantId == Guid.Empty) throw new InvalidOperationException("缺少有效租户上下文。");
        if (lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromDays(7))
            throw new ArgumentOutOfRangeException(nameof(lifetime), "Enrollment Token 有效期必须在 0-7 天之间。");
        _ = await _gatewayStore.FindAsync(context.TenantId, gatewayId, cancellationToken).ConfigureAwait(false)
            ?? throw new GatewayNotFoundException(gatewayId);

        var now = _timeProvider.GetUtcNow();
        var random = RandomNumberGenerator.GetBytes(32);
        var plaintext = EnrollmentTokenFormat.CreatePlaintext(context.TenantId, random);
        var hash = EnrollmentTokenFormat.ComputeHash(plaintext);
        var token = new EnrollmentToken(context.TenantId, Guid.NewGuid(), gatewayId, hash, purpose, now, now.Add(lifetime));
        await _store.AddAsync(token, cancellationToken).ConfigureAwait(false);
        return new IssuedEnrollmentToken(plaintext, token.Id, token.TenantId, token.GatewayId, hash, token.ExpiresAt);
    }

    public async Task<bool> RevokeAsync(
        ITenantContext context,
        Guid tokenId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        GatewayPermissionGuard.Require(context, GatewayPermissionGuard.ManagePermission);
        if (context.TenantId == Guid.Empty) throw new InvalidOperationException("缺少有效租户上下文。");
        return await _store.RevokeAsync(context.TenantId, tokenId, _timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentConsumeResult> ConsumeAsync(
        string? plaintextToken,
        CancellationToken cancellationToken = default)
    {
        if (!EnrollmentTokenFormat.TryParseTenant(plaintextToken, out var tenantId))
            return new EnrollmentConsumeResult(EnrollmentConsumeStatus.NotFound, null);
        var hash = EnrollmentTokenFormat.ComputeHash(plaintextToken!);
        var now = _timeProvider.GetUtcNow();
        var result = await _store.TryConsumeAtomicAsync(tenantId, hash, now, cancellationToken).ConfigureAwait(false);
        return result;
    }
}
