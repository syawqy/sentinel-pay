using SentinelPay.Application.Abstractions;
using SentinelPay.Application.Common;
using SentinelPay.Domain.Entities;

namespace SentinelPay.Application.Webhooks;

/// <summary>Request body of <c>POST /api/webhooks</c>.</summary>
public sealed record RegisterWebhookRequest(string Url, string Secret);

/// <summary>API representation of a registered webhook endpoint.</summary>
public sealed record WebhookEndpointResponse(Guid Id, string Url, bool IsActive, DateTime CreatedAtUtc);

/// <summary>Registers a webhook endpoint. New endpoints start receiving events from the next payment on.</summary>
public sealed class RegisterWebhookUseCase(IWebhookEndpointRepository webhooks, IUnitOfWork unitOfWork)
{
    public async Task<WebhookEndpointResponse> ExecuteAsync(RegisterWebhookRequest request, CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string[]>();
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            errors["url"] = ["Url must be an absolute http(s) URL."];
        }

        if (string.IsNullOrWhiteSpace(request.Secret) || request.Secret.Length < 8)
        {
            errors["secret"] = ["Secret must be at least 8 characters."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var endpoint = new WebhookEndpoint
        {
            Id = Guid.NewGuid(),
            Url = request.Url.Trim(),
            Secret = request.Secret,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
        };

        webhooks.Add(endpoint);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return endpoint.ToResponse();
    }
}

/// <summary>Lists registered webhook endpoints.</summary>
public sealed class ListWebhooksUseCase(IWebhookEndpointRepository webhooks)
{
    public async Task<IReadOnlyList<WebhookEndpointResponse>> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var rows = await webhooks.ListAsync(cancellationToken);
        return rows.Select(endpoint => endpoint.ToResponse()).ToList();
    }
}

internal static class WebhookMappings
{
    public static WebhookEndpointResponse ToResponse(this WebhookEndpoint endpoint) =>
        new(endpoint.Id, endpoint.Url, endpoint.IsActive, endpoint.CreatedAtUtc);
}