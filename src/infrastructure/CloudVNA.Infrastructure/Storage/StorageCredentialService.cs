using System.Security.Cryptography;
using System.Text.Json;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Audit;
using CloudVNA.Modules.Storage.Application.Security;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CloudVNA.Infrastructure.Storage;

/// <summary>解密后的凭据租约：只在内存持有明文，Dispose 时清零。</summary>
public sealed class CredentialMaterial : IDisposable
{
    private byte[]? _payload;

    internal CredentialMaterial(CredentialSummary summary, byte[] payload)
    {
        Summary = summary;
        _payload = payload;
    }

    public CredentialSummary Summary { get; }

    public bool Matches(ReadOnlySpan<byte> expectedUtf8) =>
        _payload is not null && CryptographicOperations.FixedTimeEquals(_payload, expectedUtf8);

    /// <summary>复制明文载荷供同程序集内部解析（如 Worker 构造 S3 凭据）；调用方必须在使用后清零副本。</summary>
    internal byte[] CopyPayload() =>
        _payload is null
            ? throw new ObjectDisposedException(nameof(CredentialMaterial))
            : (byte[])_payload.Clone();

    public void Dispose()
    {
        if (_payload is null) return;
        CryptographicOperations.ZeroMemory(_payload);
        _payload = null;
    }
}

/// <summary>
/// 凭据加密存储、只写元数据返回与轮换状态机；每次状态变更在同一事务内写入 Audit 事件。
/// 解析不做陈旧缓存（撤销/轮换立即生效，满足 ≤30s 约束）。
/// </summary>
public sealed class StorageCredentialService
{
    public const string ActionCreated = "storage.credential.created";
    public const string ActionRotationStarted = "storage.credential.rotation.started";
    public const string ActionRotationCompleted = "storage.credential.rotation.completed";
    public const string ActionRevoked = "storage.credential.revoked";
    private readonly CloudVnaDbContext _db;
    private readonly StorageCredentialProtector _protector;
    private readonly AuditWriter _auditWriter = new();
    private readonly string _keyId;
    private readonly TimeProvider _timeProvider;

    public StorageCredentialService(
        CloudVnaDbContext db,
        StorageCredentialProtector protector,
        string keyId,
        TimeProvider? timeProvider = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        if (string.IsNullOrWhiteSpace(keyId)) throw new ArgumentException("keyId 不能为空。", nameof(keyId));
        _keyId = keyId;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<CredentialSummary> StoreCredentialAsync(
        Guid storageProfileId,
        CredentialWriteRequest request,
        Guid actorUserId,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var transaction = await BeginReadOrWriteTransactionAsync(cancellationToken);
        var profile = await _db.StorageProfiles.SingleOrDefaultAsync(
            p => p.Id == storageProfileId, cancellationToken)
            ?? throw new InvalidOperationException("StorageProfile 不存在或不属于当前租户。");
        var hasExisting = await _db.StorageCredentials.AnyAsync(
            c => c.StorageProfileId == storageProfileId, cancellationToken);
        if (hasExisting)
            throw new InvalidOperationException("Profile 已存在凭据版本，请使用轮换接口。");
        var credential = await CreateVersionAsync(profile, 1, request, cancellationToken);
        _db.StorageCredentials.Add(credential);
        await AppendAuditAsync(
            ActionCreated, credential.Id.ToString("D"), actorUserId, correlationId,
            new { storageProfileId, versionNo = credential.VersionNo, algorithm = StorageCredential.AlgorithmVersion },
            cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(credential, hasActive: true);
    }

    public async Task<CredentialSummary> BeginRotationAsync(
        Guid storageProfileId,
        CredentialWriteRequest request,
        Guid actorUserId,
        Guid correlationId,
        TimeSpan? overlap = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var window = overlap ?? TimeSpan.FromHours(24);
        if (window <= TimeSpan.Zero || window > TimeSpan.FromDays(7))
            throw new ArgumentOutOfRangeException(nameof(overlap), "轮换窗口必须在 (0, 7 天] 内。");
        await using var transaction = await BeginReadOrWriteTransactionAsync(cancellationToken);
        var profile = await _db.StorageProfiles.SingleOrDefaultAsync(
            p => p.Id == storageProfileId, cancellationToken)
            ?? throw new InvalidOperationException("StorageProfile 不存在或不属于当前租户。");
        var credentials = await _db.StorageCredentials
            .Where(c => c.StorageProfileId == storageProfileId)
            .OrderByDescending(c => c.VersionNo)
            .ToListAsync(cancellationToken);
        var active = credentials.FirstOrDefault(c => c.Status == CredentialStatus.Active)
            ?? throw new InvalidOperationException("当前没有 Active 凭据，无法开始轮换。");
        var now = _timeProvider.GetUtcNow();
        active.MarkDraining(now.Add(window));
        var nextVersion = (credentials.Count == 0 ? 0 : credentials.Max(c => c.VersionNo)) + 1;
        var next = await CreateVersionAsync(profile, nextVersion, request, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        _db.StorageCredentials.Add(next);
        await AppendAuditAsync(
            ActionRotationStarted, next.Id.ToString("D"), actorUserId, correlationId,
            new
            {
                storageProfileId,
                previousCredentialId = active.Id,
                previousVersion = active.VersionNo,
                nextVersion = next.VersionNo,
                overlapUntil = active.OverlapUntil,
            },
            cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(next, hasActive: true);
    }

    public async Task<int> CompleteRotationAsync(
        Guid storageProfileId,
        Guid actorUserId,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var draining = await _db.StorageCredentials
            .Where(c => c.StorageProfileId == storageProfileId && c.Status == CredentialStatus.Draining)
            .ToListAsync(cancellationToken);
        if (draining.Count == 0) return 0;
        var now = _timeProvider.GetUtcNow();
        foreach (var credential in draining) credential.MarkSuperseded(now);
        await AppendAuditAsync(
            ActionRotationCompleted, storageProfileId.ToString("D"), actorUserId, correlationId,
            new { storageProfileId, supersededCount = draining.Count },
            cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return draining.Count;
    }

    public async Task RevokeCredentialAsync(
        Guid storageProfileId,
        Guid credentialId,
        Guid actorUserId,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var credential = await _db.StorageCredentials.SingleOrDefaultAsync(
            c => c.StorageProfileId == storageProfileId && c.Id == credentialId, cancellationToken)
            ?? throw new InvalidOperationException("凭据不存在或不属于当前租户。");
        credential.MarkRevoked(_timeProvider.GetUtcNow());
        await AppendAuditAsync(
            ActionRevoked, credential.Id.ToString("D"), actorUserId, correlationId,
            new { storageProfileId, versionNo = credential.VersionNo },
            cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CredentialSummary>> ListAsync(
        Guid storageProfileId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginReadOrWriteTransactionAsync(cancellationToken);
        var credentials = await _db.StorageCredentials.AsNoTracking()
            .Where(c => c.StorageProfileId == storageProfileId)
            .OrderByDescending(c => c.VersionNo)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var hasActive = credentials.Any(c => c.Status == CredentialStatus.Active);
        return credentials.Select(c => ToSummary(c, hasActive)).ToList();
    }

    /// <summary>解析可用凭据；指定 versionNo 时仅当该版本当前可用才返回，撤销/过期版本立即失败。</summary>
    public async Task<CredentialMaterial?> ResolveAsync(
        Guid storageProfileId,
        int? versionNo = null,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await BeginReadOrWriteTransactionAsync(cancellationToken);
        var query = _db.StorageCredentials.AsNoTracking().Where(c => c.StorageProfileId == storageProfileId);
        if (versionNo.HasValue) query = query.Where(c => c.VersionNo == versionNo.Value);
        var credentials = await query.OrderByDescending(c => c.VersionNo).ToListAsync(cancellationToken);
        var now = _timeProvider.GetUtcNow();
        var selected = versionNo.HasValue
            ? credentials.FirstOrDefault(c => c.IsUsableAt(now))
            : credentials.FirstOrDefault(c => c.Status == CredentialStatus.Active && c.IsUsableAt(now))
                ?? credentials.FirstOrDefault(c => c.IsUsableAt(now));
        if (selected is null) return null;
        var envelope = new CredentialEnvelope(
            selected.KeyId, StorageCredential.AlgorithmVersion, selected.Nonce, selected.Ciphertext, selected.Tag);
        var payload = await _protector.UnprotectAsync(
            envelope, new CredentialAad(selected.TenantId, selected.StorageProfileId, selected.VersionNo), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new CredentialMaterial(ToSummary(selected, hasActive: true), payload);
    }

    private async Task<IDbContextTransaction> BeginReadOrWriteTransactionAsync(CancellationToken cancellationToken) =>
        _db.Database.CurrentTransaction
        ?? await _db.Database.BeginTransactionAsync(cancellationToken);

    private async Task<StorageCredential> CreateVersionAsync(
        StorageProfile profile,
        int versionNo,
        CredentialWriteRequest request,
        CancellationToken cancellationToken)
    {
        var payload = request.SerializePayload();
        try
        {
            var envelope = await _protector.ProtectAsync(
                payload,
                new CredentialAad(profile.TenantId, profile.Id, versionNo),
                _keyId,
                cancellationToken);
            return StorageCredential.Create(
                profile, Guid.NewGuid(), versionNo, envelope.KeyId, envelope.Nonce, envelope.Ciphertext,
                envelope.Tag, _timeProvider.GetUtcNow());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    private async Task AppendAuditAsync(
        string action,
        string? targetId,
        Guid actorUserId,
        Guid correlationId,
        object metadata,
        CancellationToken cancellationToken)
    {
        var tenantId = _db.RequireTenantId();
        await _auditWriter.AppendAsync(
            _db,
            new AuditEntry(
                Guid.NewGuid(),
                tenantId,
                _timeProvider.GetUtcNow(),
                "User",
                actorUserId == Guid.Empty ? null : actorUserId,
                null,
                action,
                "storage_credential",
                targetId,
                AuditOutcome.Success,
                null,
                null,
                correlationId == Guid.Empty ? Guid.NewGuid() : correlationId,
                JsonSerializer.Serialize(metadata)),
            cancellationToken);
    }

    private static CredentialSummary ToSummary(StorageCredential credential, bool hasActive) =>
        new(
            credential.Id,
            credential.StorageProfileId,
            credential.VersionNo,
            credential.Status,
            StorageCredential.AlgorithmVersion,
            credential.CreatedAt,
            credential.ActivatedAt,
            credential.RetiredAt,
            credential.OverlapUntil,
            hasActive);
}
