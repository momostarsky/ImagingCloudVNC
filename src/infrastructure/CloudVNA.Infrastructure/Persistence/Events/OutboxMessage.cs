using CloudVNA.Modules.BuildingBlocks.Domain;

namespace CloudVNA.Infrastructure.Persistence.Events;

public enum OutboxMessageStatus
{
    Pending,
    Dispatched,
    Failed,
    DeadLetter,
}

/// <summary>events.outbox_message 持久化实体；租户业务写入与事件入队在同一个 PG 事务内完成。</summary>
public sealed class OutboxMessage : TenantScopedEntity
{
    private OutboxMessage()
    {
    }

    public OutboxMessage(
        Guid eventId,
        Guid tenantId,
        string aggregateType,
        Guid aggregateId,
        string eventType,
        string schemaVersion,
        string payload,
        string payloadSha256,
        Guid correlationId,
        DateTimeOffset occurredAt,
        DateTimeOffset availableAt) : base(tenantId)
    {
        if (eventId == Guid.Empty) throw new ArgumentException("EventId 不能为空。", nameof(eventId));
        if (aggregateId == Guid.Empty) throw new ArgumentException("AggregateId 不能为空。", nameof(aggregateId));
        if (correlationId == Guid.Empty) throw new ArgumentException("CorrelationId 不能为空。", nameof(correlationId));
        if (string.IsNullOrWhiteSpace(aggregateType)) throw new ArgumentException("AggregateType 不能为空。", nameof(aggregateType));
        if (string.IsNullOrWhiteSpace(eventType)) throw new ArgumentException("EventType 不能为空。", nameof(eventType));
        if (string.IsNullOrWhiteSpace(schemaVersion)) throw new ArgumentException("SchemaVersion 不能为空。", nameof(schemaVersion));
        if (string.IsNullOrWhiteSpace(payload)) throw new ArgumentException("Payload 不能为空。", nameof(payload));
        if (string.IsNullOrWhiteSpace(payloadSha256)
            || payloadSha256.Length != 64
            || !payloadSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("PayloadSha256 必须为 64 位十六进制。", nameof(payloadSha256));
        if (availableAt < occurredAt)
            throw new ArgumentException("AvailableAt 不得早于 OccurredAt。", nameof(availableAt));

        EventId = eventId;
        AggregateType = aggregateType;
        AggregateId = aggregateId;
        EventType = eventType;
        SchemaVersion = schemaVersion;
        Payload = payload;
        PayloadSha256 = payloadSha256.ToLowerInvariant();
        CorrelationId = correlationId;
        OccurredAt = occurredAt;
        AvailableAt = availableAt;
        Status = OutboxMessageStatus.Pending;
    }

    public Guid EventId { get; private set; }

    public string AggregateType { get; private set; } = string.Empty;

    public Guid AggregateId { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    public string SchemaVersion { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public string PayloadSha256 { get; private set; } = string.Empty;

    public Guid CorrelationId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset AvailableAt { get; private set; }

    public OutboxMessageStatus Status { get; private set; }

    public int AttemptCount { get; private set; }

    public string? LockedBy { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }
}

/// <summary>events.inbox_message 消费幂等记录；同一 (consumer_name, event_id) 仅允许一条。</summary>
public sealed class InboxMessage : TenantScopedEntity
{
    private InboxMessage()
    {
    }

    public InboxMessage(string consumerName, Guid eventId, Guid tenantId, DateTimeOffset processedAt)
        : base(tenantId)
    {
        if (string.IsNullOrWhiteSpace(consumerName))
            throw new ArgumentException("ConsumerName 不能为空。", nameof(consumerName));
        if (eventId == Guid.Empty)
            throw new ArgumentException("EventId 不能为空。", nameof(eventId));

        ConsumerName = consumerName;
        EventId = eventId;
        ProcessedAt = processedAt;
    }

    public string ConsumerName { get; private set; } = string.Empty;

    public Guid EventId { get; private set; }

    public DateTimeOffset ProcessedAt { get; private set; }
}
