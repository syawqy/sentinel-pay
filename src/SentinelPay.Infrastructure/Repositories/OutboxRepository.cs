using Microsoft.EntityFrameworkCore;
using SentinelPay.Application.Abstractions;
using SentinelPay.Domain.Entities;
using SentinelPay.Domain.Enums;
using SentinelPay.Infrastructure.Persistence;

namespace SentinelPay.Infrastructure.Repositories;

public sealed class OutboxRepository(PaymentDbContext db) : IOutboxRepository
{
    public void Add(OutboxMessage message) => db.OutboxMessages.Add(message);

    public async Task<IReadOnlyList<OutboxMessage>> ListAsync(int limit, CancellationToken cancellationToken = default) =>
        await db.OutboxMessages.AsNoTracking()
            .Include(message => message.WebhookEndpoint)
            .OrderByDescending(message => message.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<int> ProcessPendingBatchAsync(
        Func<OutboxMessage, WebhookEndpoint?, CancellationToken, Task<DeliveryOutcome>> deliver,
        int batchSize,
        int maxAttempts,
        CancellationToken cancellationToken = default)
    {
        // Claim → deliver → settle inside ONE transaction. FOR UPDATE SKIP LOCKED makes the
        // claim safe across instances: concurrent workers skip rows another worker already locked.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var claimed = await db.OutboxMessages
            .FromSqlInterpolated($"""
                SELECT * FROM outbox_messages
                WHERE "Status" = {(int)OutboxMessageStatus.Pending}
                ORDER BY "CreatedAtUtc"
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);

        var delivered = 0;
        foreach (var message in claimed)
        {
            var endpoint = await db.WebhookEndpoints
                .FirstOrDefaultAsync(webhook => webhook.Id == message.WebhookEndpointId, cancellationToken);

            var outcome = await deliver(message, endpoint, cancellationToken);

            if (!outcome.Success && outcome.Attempts == 0)
            {
                // No HTTP attempt was made (e.g. the circuit breaker is open): leave the
                // message untouched so the next poll retries it without polluting its
                // recorded attempt count.
                continue;
            }

            message.AttemptCount = outcome.Attempts;
            message.LastError = outcome.Error;

            if (outcome.Success)
            {
                message.Status = OutboxMessageStatus.Delivered;
                message.ProcessedAtUtc = DateTime.UtcNow;
                delivered++;
            }
            else if (outcome.Attempts >= maxAttempts)
            {
                // Attempts exhausted: dead-letter instead of retrying forever.
                message.Status = OutboxMessageStatus.DeadLetter;
                message.ProcessedAtUtc = DateTime.UtcNow;
            }

            // Otherwise the message stays Pending (e.g. circuit breaker open, endpoint
            // inactive) and is picked up again on the next poll.
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return delivered;
    }
}