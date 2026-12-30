using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Infrastructure.Persistence.Audit;

public enum AuditOutcome
{
    Success,
    Denied,
    Failure,
}

public sealed record AuditEntry(
    Guid AuditId,
    Guid TenantId,
    DateTimeOffset OccurredAt,
    string PrincipalType,
    Guid? PrincipalId,
    string? CredentialFingerprint,
    string Action,
    string? TargetType,
    string? TargetId,
    AuditOutcome Outcome,
    string? ReasonCode,
    string? IpHash,
    Guid CorrelationId,
    string MetadataJson);

/// <summary>audit.audit_log 只追加实体；sequence_no/previous_hash/entry_hash 由写入原语计算后固化。</summary>
public sealed class AuditLog : TenantScopedEntity
{
    private AuditLog() { }

    public AuditLog(AuditEntry entry, long sequenceNo, string previousHash, string entryHash) : base(entry.TenantId)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.AuditId == Guid.Empty || entry.TenantId == Guid.Empty || entry.CorrelationId == Guid.Empty)
            throw new ArgumentException("AuditId、TenantId 与 CorrelationId 不能为空。", nameof(entry));
        if (sequenceNo <= 0) throw new ArgumentOutOfRangeException(nameof(sequenceNo));
        if (string.IsNullOrWhiteSpace(entry.PrincipalType) || string.IsNullOrWhiteSpace(entry.Action)
            || string.IsNullOrWhiteSpace(entry.MetadataJson))
            throw new ArgumentException("PrincipalType、Action 与 MetadataJson 不能为空。", nameof(entry));
        if (!AuditHash.IsSha256(previousHash) || !AuditHash.IsSha256(entryHash))
            throw new ArgumentException("previous_hash 与 entry_hash 必须为 64 位十六进制。");
        AuditId = entry.AuditId;
        SequenceNo = sequenceNo;
        OccurredAt = AuditHash.Normalize(entry.OccurredAt);
        PrincipalType = entry.PrincipalType;
        PrincipalId = entry.PrincipalId;
        CredentialFingerprint = entry.CredentialFingerprint;
        Action = entry.Action;
        TargetType = entry.TargetType;
        TargetId = entry.TargetId;
        Outcome = entry.Outcome;
        ReasonCode = entry.ReasonCode;
        IpHash = entry.IpHash;
        CorrelationId = entry.CorrelationId;
        MetadataJson = entry.MetadataJson;
        PreviousHash = previousHash;
        EntryHash = entryHash;
    }

    public Guid AuditId { get; private set; }
    public long SequenceNo { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }
    public string PrincipalType { get; private set; } = string.Empty;
    public Guid? PrincipalId { get; private set; }
    public string? CredentialFingerprint { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string? TargetType { get; private set; }
    public string? TargetId { get; private set; }
    public AuditOutcome Outcome { get; private set; }
    public string? ReasonCode { get; private set; }
    public string? IpHash { get; private set; }
    public Guid CorrelationId { get; private set; }
    public string MetadataJson { get; private set; } = string.Empty;
    public string PreviousHash { get; private set; } = string.Empty;
    public string EntryHash { get; private set; } = string.Empty;
}

internal static class AuditHash
{
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";

    public static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

    public static DateTimeOffset Normalize(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);

    public static string Compute(AuditEntry entry, long sequenceNo, string previousHash)
    {
        var canonical = string.Join('\u001f',
            "cloudvna-audit-v1", entry.AuditId.ToString("D"), entry.TenantId.ToString("D"),
            sequenceNo.ToString(CultureInfo.InvariantCulture),
            Normalize(entry.OccurredAt).ToString("O", CultureInfo.InvariantCulture),
            entry.PrincipalType, entry.PrincipalId?.ToString("D") ?? string.Empty,
            entry.CredentialFingerprint ?? string.Empty, entry.Action, entry.TargetType ?? string.Empty,
            entry.TargetId ?? string.Empty, entry.Outcome.ToString(), entry.ReasonCode ?? string.Empty,
            entry.IpHash ?? string.Empty, entry.CorrelationId.ToString("D"), entry.MetadataJson, previousHash);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
