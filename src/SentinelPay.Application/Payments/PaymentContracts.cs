namespace SentinelPay.Application.Payments;

/// <summary>Request body of <c>POST /api/payments</c>.</summary>
public sealed record CreatePaymentRequest(decimal Amount, string Currency, string? Description);

/// <summary>Command handed to <see cref="CreatePaymentUseCase"/> together with the idempotency key and payload hash.</summary>
public sealed record CreatePaymentCommand(
    decimal Amount,
    string Currency,
    string? Description,
    string IdempotencyKey,
    string RequestHash);

/// <summary>API representation of a payment.</summary>
public sealed record PaymentResponse(
    Guid Id,
    decimal Amount,
    string Currency,
    string? Description,
    string Status,
    string IdempotencyKey,
    bool Replayed,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

internal static class PaymentMappings
{
    public static PaymentResponse ToResponse(this Domain.Entities.Payment payment, bool replayed) => new(
        payment.Id,
        payment.Amount,
        payment.Currency,
        payment.Description,
        payment.Status.ToString(),
        payment.IdempotencyKey,
        replayed,
        payment.CreatedAtUtc,
        payment.CompletedAtUtc);
}