using System.Data;
using System.Data.Common;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Rls;
using CloudVNA.Modules.Gateways.Application;
using CloudVNA.Modules.Gateways.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CloudVNA.Infrastructure.Gateways;

/// <summary>
/// PostgreSQL Enrollment Token 原子消费实现：
/// 在显式事务内通过 TenantRlsSession.SetLocalAsync 设置事务级 app.tenant_id，
/// 单条条件 UPDATE 原子消费（tenant_id + token_hash + consumed_at IS NULL + revoked_at IS NULL + expires_at &gt; now），
/// 并发请求最多一个 affected=1；未命中在同一事务内按租户查询分类失败原因。
/// </summary>
public sealed class EfEnrollmentTokenStore : IEnrollmentTokenStore
{
    private readonly CloudVnaDbContext _context;

    public EfEnrollmentTokenStore(CloudVnaDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public async Task AddAsync(EnrollmentToken token, CancellationToken cancellationToken = default)
    {
        _context.EnrollmentTokens.Add(token);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<EnrollmentToken?> FindByHashAsync(Guid tenantId, string tokenHash, CancellationToken cancellationToken = default) =>
        await _context.EnrollmentTokens
            .SingleOrDefaultAsync(t => t.TenantId == tenantId && t.TokenHash == tokenHash, cancellationToken)
            .ConfigureAwait(false);

    public async Task<EnrollmentToken?> FindAsync(Guid tenantId, Guid tokenId, CancellationToken cancellationToken = default) =>
        await _context.EnrollmentTokens
            .SingleOrDefaultAsync(t => t.TenantId == tenantId && t.Id == tokenId, cancellationToken)
            .ConfigureAwait(false);

    public async Task<bool> RevokeAsync(Guid tenantId, Guid tokenId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await TenantRlsSession.SetLocalAsync(_context, tenantId, cancellationToken).ConfigureAwait(false);
        var connection = _context.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText =
            "UPDATE gateways.enrollment_token SET revoked_at = @now " +
            "WHERE tenant_id = @tenantId AND id = @tokenId AND consumed_at IS NULL AND revoked_at IS NULL";
        AddParameter(command, "now", now);
        AddParameter(command, "tenantId", tenantId);
        AddParameter(command, "tokenId", tokenId);
        var affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return affected == 1;
    }

    public async Task<EnrollmentConsumeResult> TryConsumeAtomicAsync(
        Guid tenantId,
        string tokenHash,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await TenantRlsSession.SetLocalAsync(_context, tenantId, cancellationToken).ConfigureAwait(false);
        var connection = _context.Database.GetDbConnection();

        EnrollmentConsumeResult result;
        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction.GetDbTransaction();
            update.CommandText =
                "UPDATE gateways.enrollment_token SET consumed_at = @now " +
                "WHERE tenant_id = @tenantId AND token_hash = @tokenHash " +
                "AND consumed_at IS NULL AND revoked_at IS NULL AND expires_at > @now " +
                "RETURNING id, gateway_id, token_hash, purpose, created_at, expires_at, consumed_at, revoked_at";
            AddParameter(update, "now", now);
            AddParameter(update, "tenantId", tenantId);
            AddParameter(update, "tokenHash", tokenHash);
            await using var reader = await update.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                result = new EnrollmentConsumeResult(EnrollmentConsumeStatus.Consumed, ReadToken(reader, tenantId));
            }
            else
            {
                await reader.CloseAsync().ConfigureAwait(false);
                result = await ClassifyFailureAsync(connection, transaction.GetDbTransaction(), tenantId, tokenHash, now, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return result;
    }

    private static async Task<EnrollmentConsumeResult> ClassifyFailureAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid tenantId,
        string tokenHash,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var query = connection.CreateCommand();
        query.Transaction = transaction;
        query.CommandText =
            "SELECT id, gateway_id, token_hash, purpose, created_at, expires_at, consumed_at, revoked_at " +
            "FROM gateways.enrollment_token WHERE tenant_id = @tenantId AND token_hash = @tokenHash";
        AddParameter(query, "tenantId", tenantId);
        AddParameter(query, "tokenHash", tokenHash);
        await using var reader = await query.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return new EnrollmentConsumeResult(EnrollmentConsumeStatus.NotFound, null);
        var token = ReadToken(reader, tenantId);
        if (token.IsRevoked) return new EnrollmentConsumeResult(EnrollmentConsumeStatus.Revoked, token);
        if (token.IsConsumed) return new EnrollmentConsumeResult(EnrollmentConsumeStatus.AlreadyConsumed, token);
        if (token.IsExpired(now)) return new EnrollmentConsumeResult(EnrollmentConsumeStatus.Expired, token);
        return new EnrollmentConsumeResult(EnrollmentConsumeStatus.NotFound, token);
    }

    private static EnrollmentToken ReadToken(DbDataReader reader, Guid tenantId)
    {
        var token = new EnrollmentToken(
            tenantId,
            reader.GetGuid(0),
            reader.GetGuid(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetFieldValue<DateTimeOffset>(4),
            reader.GetFieldValue<DateTimeOffset>(5));
        if (!reader.IsDBNull(6))
        {
            token = token.WithConsumedAt(reader.GetFieldValue<DateTimeOffset>(6));
        }
        else if (!reader.IsDBNull(7))
        {
            token = token.WithRevokedAt(reader.GetFieldValue<DateTimeOffset>(7));
        }

        return token;
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
