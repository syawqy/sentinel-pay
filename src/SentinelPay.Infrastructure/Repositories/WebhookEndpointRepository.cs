using Microsoft.EntityFrameworkCore;
using SentinelPay.Application.Abstractions;
using SentinelPay.Domain.Entities;
using SentinelPay.Infrastructure.Persistence;

namespace SentinelPay.Infrastructure.Repositories;

public sealed class WebhookEndpointRepository(PaymentDbContext db) : IWebhookEndpointRepository
{
    public async Task<IReadOnlyList<WebhookEndpoint>> GetActiveAsync(CancellationToken cancellationToken = default) =>
        await db.WebhookEndpoints.AsNoTracking()
            .Where(endpoint => endpoint.IsActive)
            .OrderBy(endpoint => endpoint.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WebhookEndpoint>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.WebhookEndpoints.AsNoTracking()
            .OrderByDescending(endpoint => endpoint.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public void Add(WebhookEndpoint endpoint) => db.WebhookEndpoints.Add(endpoint);
}