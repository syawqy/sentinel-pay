using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SentinelPay.Application.Outbox;

namespace SentinelPay.IntegrationTests.Infrastructure;

/// <summary>Web-style JSON options (camelCase, case-insensitive) for reading API responses.</summary>
internal static class TestJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

/// <summary>Shared helpers for the integration and E2E tests.</summary>
internal static class TestSupport
{
    /// <summary>POST /api/payments with an Idempotency-Key header.</summary>
    public static async Task<HttpResponseMessage> PostPaymentAsync(this HttpClient client, string idempotencyKey, object payload)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments")
        {
            Content = JsonContent.Create(payload),
        };
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    /// <summary>
    /// Polls GET /api/outbox until the message for <paramref name="aggregateId"/> reaches
    /// <paramref name="status"/>. A payment fans out to every active endpoint, so pass
    /// <paramref name="endpointUrl"/> to wait for the message of one specific endpoint.
    /// </summary>
    public static async Task<OutboxMessageResponse?> WaitForOutboxMessageAsync(
        this HttpClient client,
        Guid aggregateId,
        string status,
        TimeSpan timeout,
        string? endpointUrl = null)
    {
        var deadline = DateTime.UtcNow + timeout;
        OutboxMessageResponse? latest = null;
        while (DateTime.UtcNow < deadline)
        {
            var rows = await client.GetFromJsonAsync<List<OutboxMessageResponse>>("/api/outbox?limit=500", TestJson.Options);
            var candidates = rows?.Where(row => row.AggregateId == aggregateId);
            if (endpointUrl is not null)
            {
                candidates = candidates?.Where(row => row.EndpointUrl == endpointUrl);
            }

            latest = candidates?.FirstOrDefault();
            if (latest is not null && latest.Status == status)
            {
                return latest;
            }

            await Task.Delay(250);
        }

        return latest;
    }
    public static string ComputeHmac(string secret, string payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }
}

/// <summary>Mirror of the sandbox receiver's delivery record.</summary>
public sealed record SandboxDeliveryDto(DateTime ReceivedAtUtc, string Body, string? Signature, bool SignatureValid, string? ContentType);