using Microsoft.EntityFrameworkCore;
using SentinelPay.Application.Abstractions;
using SentinelPay.Domain.Entities;
using SentinelPay.Infrastructure.Persistence;

namespace SentinelPay.Infrastructure.Repositories;

public sealed class PaymentRepository(PaymentDbContext db) : IPaymentRepository
{
    public Task<Payment?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Payments.AsNoTracking().FirstOrDefaultAsync(payment => payment.Id == id, cancellationToken);

    public Task<Payment?> GetByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default) =>
        db.Payments.AsNoTracking().FirstOrDefaultAsync(payment => payment.IdempotencyKey == idempotencyKey, cancellationToken);

    public async Task<IReadOnlyList<Payment>> ListAsync(int limit, CancellationToken cancellationToken = default) =>
        await db.Payments.AsNoTracking()
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public void Add(Payment payment) => db.Payments.Add(payment);
}