using System.Diagnostics;
using System.Text.Json;
using SentinelPay.Application.Abstractions;
using SentinelPay.Application.Common;
using SentinelPay.Domain.Entities;
using SentinelPay.Domain.Enums;
using SentinelPay.Domain.Events;

namespace SentinelPay.Application.Payments;

/// <summary>
/// Creates a payment idempotently and fans the resulting <c>PaymentSucceeded</c> event
/// out to every active webhook endpoint — payment row + outbox rows in ONE
/// <c>SaveChangesAsync</c> (transactional outbox).
/// </summary>
public sealed class CreatePaymentUseCase(
    IPaymentRepository payments,
    IWebhookEndpointRepository webhooks,
    IOutboxRepository outbox,
    IUnitOfWork unitOfWork)
{
    private static readonly JsonSerializerOptions PayloadJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<PaymentResponse> ExecuteAsync(CreatePaymentRequest request, string idempotencyKey, string requestHash, CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.Amount <= 0m)
        {
            errors["amount"] = ["Amount must be greater than zero."];
        }

        if (request.Currency is null || request.Currency.Trim().Length != 3 || !request.Currency.Trim().All(char.IsLetter))
        {
            errors["currency"] = ["Currency must be a three-letter ISO code, e.g. USD."];
        }

        if (request.Description is { Length: > 200 })
        {
            errors["description"] = ["Description must be at most 200 characters."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var existing = await payments.GetByIdempotencyKeyAsync(idempotencyKey, cancellationToken);
        if (existing is not null)
        {
            return ReplayOrConflict(existing, idempotencyKey, requestHash);
        }

        var now = DateTime.UtcNow;
        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            Amount = request.Amount,
            Currency = request.Currency.Trim().ToUpperInvariant(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Status = PaymentStatus.Pending,
            IdempotencyKey = idempotencyKey,
            RequestHash = requestHash,
            CreatedAtUtc = now,
        };

        // Gateway capture model: an accepted payment is captured synchronously.
        payment.MarkSucceeded(now);
        payments.Add(payment);

        var domainEvent = new PaymentSucceeded(payment.Id, payment.Money, payment.Description, now);
        var payload = JsonSerializer.Serialize(domainEvent, PayloadJsonOptions);
        var traceId = Activity.Current?.TraceId.ToString();
        var spanId = Activity.Current?.SpanId.ToString();

        foreach (var endpoint in await webhooks.GetActiveAsync(cancellationToken))
        {
            outbox.Add(new OutboxMessage
            {
                Id = Guid.NewGuid(),
                AggregateId = payment.Id,
                WebhookEndpointId = endpoint.Id,
                EventType = PaymentSucceeded.EventType,
                Payload = payload,
                Status = OutboxMessageStatus.Pending,
                OriginTraceId = traceId,
                OriginSpanId = spanId,
                CreatedAtUtc = now,
            });
        }

        try
        {
            // ONE ACID transaction: payment + all outbox rows commit together (or not at all).
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            // Lost a race on the unique idempotency key: fall back to the winner's row.
            var winner = await payments.GetByIdempotencyKeyAsync(idempotencyKey, cancellationToken);
            if (winner is null)
            {
                throw;
            }

            return ReplayOrConflict(winner, idempotencyKey, requestHash);
        }

        return payment.ToResponse(replayed: false);
    }

    private static PaymentResponse ReplayOrConflict(Payment existing, string idempotencyKey, string requestHash)
    {
        if (!string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            throw new ConflictException($"Idempotency-Key '{idempotencyKey}' was already used with a different request payload.");
        }

        return existing.ToResponse(replayed: true);
    }
}