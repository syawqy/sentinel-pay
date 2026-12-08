using System.Text;
using SentinelPay.Application.Abstractions;
using SentinelPay.Domain.Entities;

namespace SentinelPay.Infrastructure.Outbox;

public interface IWebhookDispatcher
{
    /// <summary>Delivers one outbox message to its endpoint (signed, with retry-aware client).</summary>
    Task<DeliveryOutcome> DeliverAsync(OutboxMessage message, WebhookEndpoint? endpoint, CancellationToken cancellationToken = default);
}

/// <summary>
/// Sends one outbox message to a webhook endpoint: JSON payload + <c>X-Signature</c>
/// (HMAC-SHA256 of the payload) + <c>X-Event-Type</c>/<c>X-Delivery-Id</c> headers, through
/// the named "webhook" HttpClient whose resilience pipeline provides retry with exponential
/// backoff + jitter, per-attempt timeout and a circuit breaker.
/// </summary>
public sealed class WebhookDispatcher(IHttpClientFactory httpClientFactory) : IWebhookDispatcher
{
    public const string HttpClientName = "webhook";

    public async Task<DeliveryOutcome> DeliverAsync(OutboxMessage message, WebhookEndpoint? endpoint, CancellationToken cancellationToken = default)
    {
        if (endpoint is null)
        {
            return new DeliveryOutcome(false, 0, $"Webhook endpoint '{message.WebhookEndpointId}' was not found.");
        }

        if (!endpoint.IsActive)
        {
            return new DeliveryOutcome(false, 0, $"Webhook endpoint '{endpoint.Id}' is inactive.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Url)
        {
            Content = new StringContent(message.Payload, Encoding.UTF8, "application/json"),
        };

        request.Headers.TryAddWithoutValidation(HmacSignatureCalculator.HeaderName, HmacSignatureCalculator.Sign(endpoint.Secret, message.Payload));
        request.Headers.TryAddWithoutValidation("X-Event-Type", message.EventType);
        request.Headers.TryAddWithoutValidation("X-Delivery-Id", message.Id.ToString());
        request.Headers.TryAddWithoutValidation("User-Agent", "SentinelPay/1.0 (outbox-dispatcher)");

        var counter = new AttemptCounter();
        request.Options.Set(AttemptCountingHandler.CounterKey, counter);

        try
        {
            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            var attempts = Math.Max(counter.Attempts, 1);
            return response.IsSuccessStatusCode
                ? new DeliveryOutcome(true, attempts, null)
                : new DeliveryOutcome(false, attempts, $"Endpoint answered HTTP {(int)response.StatusCode} {response.ReasonPhrase}.".Trim());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new DeliveryOutcome(false, Math.Max(counter.Attempts, 1), ex.Message);
        }
    }
}