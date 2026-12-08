using SentinelPay.Application.Abstractions;

namespace SentinelPay.Application.Outbox;

/// <summary>API representation of an outbox message (delivery log).</summary>
public sealed record OutboxMessageResponse(
    Guid Id,
    Guid AggregateId,
    string EventType,
    string Status,
    int AttemptCount,
    string? LastError,
    string Payload,
    string? EndpointUrl,
    DateTime CreatedAtUtc,
    DateTime? ProcessedAtUtc);

/// <summary>Lists outbox messages (newest first) — the delivery log exposed for demo and tests.</summary>
public sealed class GetOutboxMessagesUseCase(IOutboxRepository outbox)
{
    public async Task<IReadOnlyList<OutboxMessageResponse>> ExecuteAsync(int limit, CancellationToken cancellationToken = default)
    {
        var rows = await outbox.ListAsync(Math.Clamp(limit, 1, 500), cancellationToken);
        return rows.Select(message => new OutboxMessageResponse(
            message.Id,
            message.AggregateId,
            message.EventType,
            message.Status.ToString(),
            message.AttemptCount,
            message.LastError,
            message.Payload,
            message.WebhookEndpoint?.Url,
            message.CreatedAtUtc,
            message.ProcessedAtUtc)).ToList();
    }
}