using SentinelPay.Domain.Entities;

namespace SentinelPay.Application.Abstractions;

/// <summary>Unit of work: one <c>SaveChanges</c> = one ACID transaction.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IPaymentRepository
{
    Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Payment>> ListAsync(int limit, CancellationToken cancellationToken = default);

    void Add(Payment payment);
}

public interface IWebhookEndpointRepository
{
    Task<IReadOnlyList<WebhookEndpoint>> GetActiveAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WebhookEndpoint>> ListAsync(CancellationToken cancellationToken = default);

    void Add(WebhookEndpoint endpoint);
}

/// <summary>Outcome of one webhook delivery round.</summary>
/// <param name="Success">True when the endpoint answered with a 2xx status.</param>
/// <param name="Attempts">HTTP attempts made for this round (retries included).</param>
/// <param name="Error">Human-readable failure reason, if any.</param>
public readonly record struct DeliveryOutcome(bool Success, int Attempts, string? Error);

public interface IOutboxRepository
{
    void Add(OutboxMessage message);

    Task<IReadOnlyList<OutboxMessage>> ListAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Claims a batch of pending messages with <c>SELECT ... FOR UPDATE SKIP LOCKED</c>
    /// (safe across instances), delivers each one through <paramref name="deliver"/> and
    /// settles the result — all inside one transaction.
    /// </summary>
    /// <param name="deliver">Dispatch callback; receives the message and its endpoint (null when missing/inactive).</param>
    /// <param name="batchSize">Maximum messages claimed per call.</param>
    /// <param name="maxAttempts">A message that fails this many recorded attempts becomes DeadLetter.</param>
    /// <returns>Number of messages delivered in this batch.</returns>
    Task<int> ProcessPendingBatchAsync(
        Func<OutboxMessage, WebhookEndpoint?, CancellationToken, Task<DeliveryOutcome>> deliver,
        int batchSize,
        int maxAttempts,
        CancellationToken cancellationToken = default);
}