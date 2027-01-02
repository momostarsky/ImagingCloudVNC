using System.Security.Cryptography;
using System.Text.Json;
using CloudVNA.Infrastructure.Persistence;
using CloudVNA.Infrastructure.Persistence.Audit;
using CloudVNA.Modules.Storage.Application.Orphans;
using CloudVNA.Modules.Storage.Application.S3;
using CloudVNA.Modules.Storage.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace CloudVNA.Infrastructure.Storage;

/// <summary>
/// Orphan GC 批次执行器：按当前租户读取 Profile 与 StorageObject 引用，经 Profile 凭据创建隔离 S3 Provider，
/// 仅删除当次有效候选；dry-run 与执行共享同一选择算法，执行批次写入 Audit 事件。
/// </summary>
public sealed class StorageOrphanGcService : IOrphanGcRunner
{
    public const string ActionOrphanGcBatch = "storage.orphan_gc.batch";
    private readonly CloudVnaDbContext _db;
    private readonly IS3ProviderFactory _providerFactory;
    private readonly StorageCredentialService _credentialService;
    private readonly AuditWriter _auditWriter = new();
    private readonly TimeProvider _timeProvider;

    public StorageOrphanGcService(
        CloudVnaDbContext db,
        IS3ProviderFactory providerFactory,
        StorageCredentialService credentialService,
        TimeProvider? timeProvider = null)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _providerFactory = providerFactory ?? throw new ArgumentNullException(nameof(providerFactory));
        _credentialService = credentialService ?? throw new ArgumentNullException(nameof(credentialService));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<OrphanGcExecutionResult> RunAsync(
        OrphanGcRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var profile = await LoadProfileAsync(request.StorageProfileId, cancellationToken);
        using var material = await _credentialService.ResolveAsync(
                request.StorageProfileId, cancellationToken: cancellationToken)
            ?? throw new InvalidOperationException("StorageProfile 没有可用凭据，无法执行 Orphan GC。");
        var credentials = ParseCredentials(material);
        var provider = _providerFactory.Create(profile, credentials);
        try
        {
            if (provider is not IS3OrphanObjectStore store)
            {
                throw new InvalidOperationException("当前 S3 Provider 不支持 Orphan GC 所需的受控列举/删除。");
            }

            return await ExecuteWithStoreAsync(profile, store, request, cancellationToken);
        }
        finally
        {
            await provider.DisposeAsync();
        }
    }

    /// <summary>使用调用方提供的列举/删除能力执行批次（供受控测试与工具复用）。</summary>
    public async Task<OrphanGcExecutionResult> ExecuteWithStoreAsync(
        StorageProfile profile,
        IS3OrphanObjectStore store,
        OrphanGcRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = _db.RequireTenantId();
        var policy = new OrphanGcPolicy(
            tenantId, profile.Id, profile.BucketName, profile.KeyPrefix, request.GracePeriod);
        var now = _timeProvider.GetUtcNow();
        var ownedTransaction = _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            var referencedKeys = await _db.StorageObjects.AsNoTracking()
                .Where(item => item.StorageProfileId == profile.Id)
                .Select(item => item.ObjectKey)
                .ToListAsync(cancellationToken);
            var bucketObjects = await ListAllAsync(store, policy.ProfileKeyPrefix, cancellationToken);
            var snapshot = new OrphanReferenceSnapshot(
                referencedKeys, request.ProtectedKeys, request.ProtectedPrefixes);
            var batchPlan = OrphanGcBatch.Plan(policy, bucketObjects, snapshot, now);
            var report = batchPlan.Report;
            var batchId = Guid.NewGuid().ToString("D");
            if (request.DryRun)
            {
                await CommitIfOwnedAsync(ownedTransaction, cancellationToken);
                return new OrphanGcExecutionResult(batchId, true, report, [], [], null);
            }

            var deleted = new List<string>();
            var failures = new List<OrphanDeleteFailure>();
            foreach (var entry in batchPlan.DeletePlan.Allowed)
            {
                try
                {
                    await store.DeleteObjectAsync(entry.RelativeKey, null, cancellationToken);
                    deleted.Add(entry.Key);
                }
                catch (S3ProviderException exception)
                {
                    failures.Add(new OrphanDeleteFailure(entry.Key, exception.Category.ToString(), exception.Operation));
                }
            }

            var auditId = Guid.NewGuid();
            var metadata = OrphanGcBatch.BuildAuditMetadata(
                batchId, policy, report, deleted, failures, batchPlan.DeletePlan.Blocked.Count);
            await _auditWriter.AppendAsync(
                _db,
                new AuditEntry(
                    auditId,
                    tenantId,
                    now,
                    "SystemJob",
                    request.ActorUserId,
                    null,
                    ActionOrphanGcBatch,
                    "storage_profile",
                    profile.Id.ToString("D"),
                    failures.Count == 0 ? AuditOutcome.Success : AuditOutcome.Failure,
                    null,
                    null,
                    request.CorrelationId ?? Guid.NewGuid(),
                    metadata),
                cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            await CommitIfOwnedAsync(ownedTransaction, cancellationToken);
            return new OrphanGcExecutionResult(batchId, false, report, deleted, failures, auditId);
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    private async Task<StorageProfile> LoadProfileAsync(Guid storageProfileId, CancellationToken cancellationToken)
    {
        var ownedTransaction = _db.Database.CurrentTransaction is null
            ? await _db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            var profile = await _db.StorageProfiles.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == storageProfileId, cancellationToken)
                ?? throw new InvalidOperationException("StorageProfile 不存在或不属于当前租户。");
            await CommitIfOwnedAsync(ownedTransaction, cancellationToken);
            return profile;
        }
        finally
        {
            if (ownedTransaction is not null)
            {
                await ownedTransaction.DisposeAsync();
            }
        }
    }

    private static async Task CommitIfOwnedAsync(
        IDbContextTransaction? ownedTransaction,
        CancellationToken cancellationToken)
    {
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }
    }

    private static async Task<IReadOnlyList<OrphanBucketObject>> ListAllAsync(
        IS3OrphanObjectStore store,
        string prefix,
        CancellationToken cancellationToken)
    {
        var all = new List<OrphanBucketObject>();
        var seenTokens = new HashSet<string>(StringComparer.Ordinal);
        string? continuationToken = null;
        while (true)
        {
            var page = await store.ListObjectsAsync(prefix, continuationToken, cancellationToken);
            all.AddRange(page.Objects);
            continuationToken = page.NextContinuationToken;
            if (string.IsNullOrEmpty(continuationToken))
            {
                return all;
            }

            if (!seenTokens.Add(continuationToken))
            {
                throw new InvalidOperationException("S3 列举返回重复 ContinuationToken，终止以避免死循环。");
            }
        }
    }

    private static S3ProviderCredentials ParseCredentials(CredentialMaterial material)
    {
        var payload = material.CopyPayload();
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            var accessKey = root.GetProperty("accessKeyId").GetString();
            var secretKey = root.GetProperty("secretAccessKey").GetString();
            var sessionToken = root.TryGetProperty("sessionToken", out var tokenElement)
                && tokenElement.ValueKind == JsonValueKind.String
                ? tokenElement.GetString()
                : null;
            return new S3ProviderCredentials(
                accessKey ?? throw new InvalidOperationException("凭据载荷缺少 accessKeyId。"),
                secretKey ?? throw new InvalidOperationException("凭据载荷缺少 secretAccessKey。"),
                sessionToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }
}

/// <summary>从 Base64 32 字节配置加载凭据 KEK 的只读提供者；每次返回副本，由加密器负责清零。</summary>
public sealed class StaticCredentialKeyProvider : CloudVNA.Modules.Storage.Application.Security.ICredentialKeyProvider
{
    private readonly byte[] _key;

    public StaticCredentialKeyProvider(string base64Key)
    {
        if (string.IsNullOrWhiteSpace(base64Key))
        {
            throw new ArgumentException("凭据 KEK 配置不能为空。", nameof(base64Key));
        }

        _key = Convert.FromBase64String(base64Key.Trim());
        if (_key.Length != 32)
        {
            CryptographicOperations.ZeroMemory(_key);
            throw new ArgumentException("凭据 KEK 必须为 Base64 编码的 32 字节。", nameof(base64Key));
        }
    }

    public ValueTask<byte[]> GetKeyAsync(string keyId, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult((byte[])_key.Clone());
}
