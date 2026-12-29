namespace CloudVNA.Infrastructure.Persistence.Events;

/// <summary>从 events.outbox_message 租约认领后交给消费处理器的事件信封（不含可信租户声明，租户由上下文恢复）。</summary>
public sealed record OutboxEnvelope(
    Guid EventId,
    Guid TenantId,
    string AggregateType,
    Guid AggregateId,
    string EventType,
    string SchemaVersion,
    string Payload,
    string PayloadSha256,
    Guid CorrelationId,
    DateTimeOffset OccurredAt,
    DateTimeOffset AvailableAt,
    int AttemptCount);
