using SentinelPay.Domain.Enums;

namespace SentinelPay.Domain.Entities;

/// <summary>
/// Transactional outbox row: written in the same <c>SaveChanges</c> as the payment it
/// belongs to, then delivered to one webhook endpoint by the background worker.
/// </summary>
public class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Id of the aggregate that produced this event (a <see cref="Payment"/>).</summary>
    public Guid AggregateId { get; set; }

    public Guid WebhookEndpointId { get; set; }

    public WebhookEndpoint? WebhookEndpoint { get; set; }

    /// <summary>Domain event type name, e.g. <c>PaymentSucceeded</c>.</summary>
    public string EventType { get; set; } = null!;

    /// <summary>JSON-serialized domain event; this exact payload is what gets signed and delivered.</summary>
    public string Payload { get; set; } = null!;

    public OutboxMessageStatus Status { get; set; } = OutboxMessageStatus.Pending;

    /// <summary>Delivery attempts recorded for this message (HTTP attempts across retries).</summary>
    public int AttemptCount { get; set; }

    public string? LastError { get; set; }

    /// <summary>W3C trace id of the request that created this message; lets the outbox worker
    /// continue the original distributed trace when it delivers.</summary>
    public string? OriginTraceId { get; set; }

    public string? OriginSpanId { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? ProcessedAtUtc { get; set; }
}