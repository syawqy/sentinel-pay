using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using SentinelPay.Application.Outbox;
using SentinelPay.Application.Payments;
using SentinelPay.IntegrationTests.Infrastructure;
using Xunit;

namespace SentinelPay.IntegrationTests.E2E;

/// <summary>
/// End-to-end flow against the deployed app (public URL). Gated by the E2E_BASE_URL
/// environment variable: the offline <c>make test</c> skips it, <c>make e2e</c> runs it.
/// Flow: register webhook → idempotent payment (×2, identical replay) → sandbox delivery
/// with a valid HMAC signature → outbox row Delivered.
/// </summary>
public sealed class E2EFlowTests
{
    private static readonly string? BaseUrl = Environment.GetEnvironmentVariable("E2E_BASE_URL");

    [Fact]
    public async Task FullFlow_IdempotentPaymentDeliveredToSandboxReceiver()
    {
        if (BaseUrl is null)
        {
            return; // Offline: skipped.
        }

        using var http = new HttpClient { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(60) };

        var register = await http.PostAsJsonAsync("/api/webhooks", new { url = $"{BaseUrl}/sandbox/webhook", secret = "sentinel-sandbox-secret" });
        register.IsSuccessStatusCode.Should().BeTrue(await register.Content.ReadAsStringAsync());

        var idempotencyKey = $"e2e-{Guid.NewGuid()}";
        var payload = new { amount = 49.90m, currency = "IDR", description = "e2e order" };

        var first = await http.PostPaymentAsync(idempotencyKey, payload);
        var second = await http.PostPaymentAsync(idempotencyKey, payload);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        second.StatusCode.Should().Be(HttpStatusCode.Created);

        var firstBody = await first.Content.ReadAsStringAsync();
        var secondBody = await second.Content.ReadAsStringAsync();
        secondBody.Should().Be(firstBody, "the replay returns the stored response");

        var payment = JsonSerializer.Deserialize<PaymentResponse>(firstBody, TestJson.Options)!;
        payment.Status.Should().Be("Succeeded");

        var delivery = await WaitForSandboxDeliveryAsync(http, payment.Id);
        delivery.Should().NotBeNull("the outbox worker should deliver within the timeout");
        delivery!.SignatureValid.Should().BeTrue();
        delivery.Signature.Should().Be(TestSupport.ComputeHmac("sentinel-sandbox-secret", delivery.Body));

        // The payment fans out to every registered sandbox endpoint (repeated E2E runs
        // accumulate endpoints with the same URL): wait until all of its rows are delivered.
        var deliveredDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        List<OutboxMessageResponse> paymentRows = [];
        while (DateTime.UtcNow < deliveredDeadline)
        {
            var rows = await http.GetFromJsonAsync<List<OutboxMessageResponse>>("/api/outbox?limit=500", TestJson.Options);
            paymentRows = rows!.Where(row => row.AggregateId == payment.Id).ToList();
            if (paymentRows.Count > 0 && paymentRows.All(row => row.Status == "Delivered"))
            {
                break;
            }

            await Task.Delay(500);
        }

        paymentRows.Should().NotBeEmpty();
        paymentRows.Should().OnlyContain(row => row.Status == "Delivered");
    }

    private static async Task<SandboxDeliveryDto?> WaitForSandboxDeliveryAsync(HttpClient http, Guid paymentId)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var deliveries = await http.GetFromJsonAsync<List<SandboxDeliveryDto>>("/sandbox/webhook/deliveries?count=100", TestJson.Options);
            var delivery = deliveries?.FirstOrDefault(item => item.Body.Contains(paymentId.ToString()));
            if (delivery is not null)
            {
                return delivery;
            }

            await Task.Delay(1000);
        }

        return null;
    }
}