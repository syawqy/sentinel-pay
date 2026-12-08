using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using SentinelPay.Application.Payments;
using SentinelPay.Infrastructure.Outbox;
using SentinelPay.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.Server;
using WireMock.Settings;
using Xunit;

namespace SentinelPay.IntegrationTests.Scenarios;

/// <summary>
/// Scenario 4 — HMAC verification: the delivered payload carries an X-Signature header whose
/// value equals HMAC-SHA256(endpoint secret, payload); a different secret produces a different
/// signature, and the signed body is the PaymentSucceeded event.
/// </summary>
[Collection("Scenarios")]
public sealed class HmacSignatureVerificationTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    private readonly HttpClient _client = factory.CreateClient();
    private const string Secret = "whsec_hmac_verification_1";

    [Fact]
    public async Task DeliveredPayload_CarriesValidHmacSignature()
    {
        using var wireMock = WireMockServer.Start();
        wireMock.Given(Request.Create().UsingPost().WithPath("/hooks")).ThenRespondWithStatusCode(200);

        var register = await _client.PostAsJsonAsync("/api/webhooks", new { url = $"{wireMock.Url}/hooks", secret = Secret });
        register.IsSuccessStatusCode.Should().BeTrue();

        var idempotencyKey = $"hmac-{Guid.NewGuid()}";
        var response = await _client.PostPaymentAsync(idempotencyKey, new { amount = 123.45m, currency = "USD", description = "signed order" });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var payment = await response.Content.ReadFromJsonAsync<PaymentResponse>(TestJson.Options);

        var message = await _client.WaitForOutboxMessageAsync(payment!.Id, "Delivered", TimeSpan.FromSeconds(30), $"{wireMock.Url}/hooks");
        message!.Status.Should().Be("Delivered");

        var entry = wireMock.LogEntries
            .Where(record => record.RequestMessage.Body is not null && record.RequestMessage.Body.Contains(payment.Id.ToString()))
            .LastOrDefault();
        entry.Should().NotBeNull("the webhook should have been delivered");

        var body = entry!.RequestMessage.Body!;
        var headers = entry.RequestMessage.Headers;
        var signature = headers.TryGetValue(HmacSignatureCalculator.HeaderName, out var values) ? values.FirstOrDefault() : null;

        signature.Should().NotBeNull("every delivery carries an X-Signature header");
        signature!.Should().Be(TestSupport.ComputeHmac(Secret, body), "the signature must match an independent HMAC-SHA256 computation");
        TestSupport.ComputeHmac("wrong-secret", body).Should().NotBe(signature, "a different secret must produce a different signature");

        // The signed payload is the PaymentSucceeded event; the event type lives on the row.
        message.EventType.Should().Be("PaymentSucceeded");
        using var document = JsonDocument.Parse(body);
        document.RootElement.GetProperty("paymentId").GetString().Should().Be(payment.Id.ToString());
        document.RootElement.GetProperty("money").GetProperty("amount").GetDecimal().Should().Be(123.45m);
        document.RootElement.GetProperty("money").GetProperty("currency").GetString().Should().Be("USD");
    }
}