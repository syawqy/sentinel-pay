namespace SentinelPay.Domain.Enums;

/// <summary>Lifecycle of a <see cref="Entities.Payment"/>.</summary>
public enum PaymentStatus
{
    Pending = 0,
    Succeeded = 1,
    Failed = 2,
}