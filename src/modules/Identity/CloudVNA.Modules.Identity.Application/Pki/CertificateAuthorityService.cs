using CloudVNA.Modules.BuildingBlocks.Domain;
using CloudVNA.Modules.Identity.Domain;

namespace CloudVNA.Modules.Identity.Application.Pki;

public sealed class CertificateAuthorizationException : UnauthorizedAccessException
{
    public CertificateAuthorizationException(string permissionCode)
        : base($"缺少所需权限：{permissionCode}")
    {
        PermissionCode = permissionCode;
    }

    public string PermissionCode { get; }

    public int StatusCode => 403;
}

public sealed record IssuedCertificateCredential(
    CertificateCredential Credential,
    IReadOnlyList<byte[]> ChainDer);

/// <summary>机器证书签发编排：授权 → CSR 校验 → CA 签名 → 凭证入库（PendingActivation）；服务端不接触 Gateway 私钥。</summary>
public sealed class CertificateAuthorityService
{
    public const string IssuePermission = "certificate.issue";
    public const string ReadPermission = "certificate.read";

    private readonly CsrValidator _validator;
    private readonly IMachineCertificateAuthority _authority;
    private readonly ICertificateCredentialStore _store;
    private readonly Func<Guid, Guid, CancellationToken, Task<bool>> _gatewayExists;
    private readonly TimeProvider _timeProvider;

    public CertificateAuthorityService(
        CsrValidator validator,
        IMachineCertificateAuthority authority,
        ICertificateCredentialStore store,
        Func<Guid, Guid, CancellationToken, Task<bool>> gatewayExists,
        TimeProvider? timeProvider = null)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _authority = authority ?? throw new ArgumentNullException(nameof(authority));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _gatewayExists = gatewayExists ?? throw new ArgumentNullException(nameof(gatewayExists));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<IssuedCertificateCredential> IssueAsync(
        ITenantContext context,
        Guid gatewayId,
        byte[] csrDer,
        TimeSpan? validity = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(IssuePermission))
            throw new CertificateAuthorizationException(IssuePermission);
        if (context.TenantId == Guid.Empty)
            throw new InvalidOperationException("缺少有效租户上下文。");
        if (!await _gatewayExists(context.TenantId, gatewayId, cancellationToken).ConfigureAwait(false))
            throw new KeyNotFoundException("Gateway 不存在或不属于当前租户。");

        var validated = _validator.Validate(csrDer, gatewayId);
        var now = _timeProvider.GetUtcNow();
        var issued = await _authority.SignAsync(validated, now, validity ?? TimeSpan.FromDays(90), cancellationToken)
            .ConfigureAwait(false);
        var credential = new CertificateCredential(context.TenantId, Guid.NewGuid(), gatewayId, issued.LeafCertificateDer, now);
        await _store.AddAsync(credential, cancellationToken).ConfigureAwait(false);
        return new IssuedCertificateCredential(credential, issued.ChainDer);
    }

    public async Task<CertificateCredential?> GetAsync(
        ITenantContext context,
        Guid credentialId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.Permissions.Contains(ReadPermission))
            throw new CertificateAuthorizationException(ReadPermission);
        return await _store.FindAsync(context.TenantId, credentialId, cancellationToken).ConfigureAwait(false);
    }
}

public interface ICertificateActivationAuditSink
{
    void Record(CertificateActivationAudit audit);
}

public sealed record CertificateActivationAudit(
    DateTimeOffset OccurredAt,
    Guid TenantId,
    Guid CredentialId,
    Guid GatewayId,
    string SerialNumber,
    string DerSha256,
    string Outcome,
    Guid? ActorMembershipId);

public sealed class InMemoryCertificateActivationAuditSink : ICertificateActivationAuditSink
{
    private readonly List<CertificateActivationAudit> _audits = [];
    private readonly object _gate = new();

    public IReadOnlyList<CertificateActivationAudit> Audits
    {
        get
        {
            lock (_gate)
            {
                return _audits.ToList();
            }
        }
    }

    public void Record(CertificateActivationAudit audit)
    {
        lock (_gate)
        {
            _audits.Add(audit);
        }
    }
}

/// <summary>PendingActivation → Active 状态机与激活审计：幂等/并发仅一次迁移并仅写一条迁移审计。</summary>
public sealed class CertificateActivationService
{
    private readonly ICertificateCredentialStore _store;
    private readonly ICertificateActivationAuditSink _auditSink;
    private readonly TimeProvider _timeProvider;

    public CertificateActivationService(
        ICertificateCredentialStore store,
        ICertificateActivationAuditSink auditSink,
        TimeProvider? timeProvider = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _auditSink = auditSink ?? throw new ArgumentNullException(nameof(auditSink));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<CertificateActivationAttempt> ActivateAsync(
        Guid tenantId,
        string derSha256,
        Guid? actorMembershipId = null,
        CancellationToken cancellationToken = default)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("tenantId 不能为空。", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(derSha256) || derSha256.Length != 64)
            throw new ArgumentException("derSha256 必须为 64 位十六进制。", nameof(derSha256));
        var now = _timeProvider.GetUtcNow();
        var attempt = await _store.TryActivateAtomicAsync(tenantId, derSha256.ToLowerInvariant(), now, cancellationToken)
            .ConfigureAwait(false);
        if (attempt.Transitioned && attempt.Credential is not null)
        {
            _auditSink.Record(new CertificateActivationAudit(
                now,
                tenantId,
                attempt.Credential.Id,
                attempt.Credential.GatewayId,
                attempt.Credential.SerialNumber,
                attempt.Credential.DerSha256,
                "Activated",
                actorMembershipId));
        }

        return attempt;
    }
}
