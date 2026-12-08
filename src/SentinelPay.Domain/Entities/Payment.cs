using SentinelPay.Domain.Enums;
using SentinelPay.Domain.ValueObjects;

namespace SentinelPay.Domain.Entities;

/// <summary>
/// A customer payment captured by the gateway. Created idempotently:
/// <see cref="IdempotencyKey"/> + <see cref="RequestHash"/> make retries of the same
/// request replay the original result instead of booking twice.
/// </summary>
public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public decimal Amount { get; set; }

    public string Currency { get; set; } = null!;

    public string? Description { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;

    /// <summary>Client-supplied key that makes <c>POST /api/payments</c> safe to retry.</summary>
    public string IdempotencyKey { get; set; } = null!;

    /// <summary>SHA-256 (hex) of the create-payment request payload; detects key reuse with a different payload.</summary>
    public string RequestHash { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    /// <summary>The payment's money as a domain value object.</summary>
    public Money Money => new(Amount, Currency);

    /// <summary>Gateway capture model: a payment that is accepted is captured synchronously.</summary>
    public void MarkSucceeded(DateTime completedAtUtc)
    {
        Status = PaymentStatus.Succeeded;
        CompletedAtUtc = completedAtUtc;
    }
}