using SentinelPay.Domain.ValueObjects;

namespace SentinelPay.Domain.Events;

/// <summary>
/// Domain event raised when a payment is captured. Serialized into the outbox payload
/// and delivered verbatim (signed) to every active webhook endpoint.
/// </summary>
public sealed record PaymentSucceeded(Guid PaymentId, Money Money, string? Description, DateTime OccurredAtUtc)
{
    public const string EventType = nameof(PaymentSucceeded);
}