using CloudVNA.Modules.Identity.Application.Oidc;

namespace CloudVNA.Modules.Identity.Application.Revocation;

public interface ITokenRevocationChecker
{
    bool IsRevoked(OidcTokenClaims claims);
}

/// <summary>
/// 访问令牌吊销存储：支持按 jti 精确吊销与按用户吊销版本（revocation epoch）全量吊销；
/// 校验时同时检查 jti 黑名单与签发时间/版本，吊销后令牌不可用且与其他用户隔离。
/// </summary>
public sealed class TokenRevocationStore : ITokenRevocationChecker
{
    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<string, DateTimeOffset> _revokedJti = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, UserRevocationState> _users = [];
    private readonly object _gate = new();

    public TokenRevocationStore(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public void RevokeToken(string? jwtId, DateTimeOffset expiresAt)
    {
        if (string.IsNullOrWhiteSpace(jwtId))
        {
            throw new ArgumentException("jti 不能为空。", nameof(jwtId));
        }

        lock (_gate)
        {
            _revokedJti[jwtId] = expiresAt;
        }
    }

    public long RevokeAllForUser(Guid userId)
    {
        if (userId == Guid.Empty) throw new ArgumentException("UserId 不能为空。", nameof(userId));
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            var nextVersion = _users.TryGetValue(userId, out var existing) ? existing.Version + 1 : 1;
            _users[userId] = new UserRevocationState(nextVersion, now);
            return nextVersion;
        }
    }

    public long GetUserVersion(Guid userId)
    {
        lock (_gate)
        {
            return _users.TryGetValue(userId, out var existing) ? existing.Version : 0;
        }
    }

    public int PurgeExpired()
    {
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            var expired = _revokedJti.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToList();
            foreach (var key in expired)
            {
                _revokedJti.Remove(key);
            }

            return expired.Count;
        }
    }

    public bool IsRevoked(OidcTokenClaims claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        var now = _timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (claims.JwtId is not null
                && _revokedJti.TryGetValue(claims.JwtId, out var revokedUntil)
                && revokedUntil > now)
            {
                return true;
            }

            if (_users.TryGetValue(claims.UserId, out var state)
                && claims.IssuedAt <= state.RevokedBefore)
            {
                return true;
            }

            return false;
        }
    }

    private sealed record UserRevocationState(long Version, DateTimeOffset RevokedBefore);
}
