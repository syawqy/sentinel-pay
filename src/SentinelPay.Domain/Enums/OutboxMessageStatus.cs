namespace SentinelPay.Domain.Enums;

/// <summary>Delivery lifecycle of an <see cref="Entities.OutboxMessage"/>.</summary>
public enum OutboxMessageStatus
{
    Pending = 0,
    Delivered = 1,
    DeadLetter = 2,
}