using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using SentinelPay.Application.Payments;
using SentinelPay.IntegrationTests.Infrastructure;
using WireMock.RequestBuilders;
using WireMock.Server;
using WireMock.Settings;
using Xunit;

namespace SentinelPay.IntegrationTests.Scenarios;

/// <summary>
/// Scenario 3 — webhook retry & dead-letter: an endpoint that always answers 500 is retried
/// (exponential backoff + jitter through the Polly pipeline) until the message becomes
/// DeadLetter after the configured number of attempts.
/// </summary>
[Collection("Scenarios")]
public sealed class WebhookRetryAndDeadLetterTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task EndpointAnswering500_RetriesThenDeadLetters()
    {
        using var wireMock = WireMockServer.Start();
        wireMock.Given(Request.Create().UsingPost().WithPath("/hooks")).ThenRespondWithStatusCode(500);

        var register = await _client.PostAsJsonAsync("/api/webhooks", new { url = $"{wireMock.Url}/hooks", secret = "whsec_dead_letter_1" });
        register.IsSuccessStatusCode.Should().BeTrue();

        var idempotencyKey = $"deadletter-{Guid.NewGuid()}";
        var response = await _client.PostPaymentAsync(idempotencyKey, new { amount = 7.5m, currency = "USD", description = "doomed order" });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var payment = await response.Content.ReadFromJsonAsync<PaymentResponse>(TestJson.Options);

        var message = await _client.WaitForOutboxMessageAsync(payment!.Id, "DeadLetter", TimeSpan.FromSeconds(45), $"{wireMock.Url}/hooks");
        message.Should().NotBeNull("the message should eventually be dead-lettered");
        message!.Status.Should().Be("DeadLetter");
        message.AttemptCount.Should().Be(5, "five delivery attempts were configured");
        message.LastError.Should().NotBeNullOrEmpty();

        // WireMock saw at least the five recorded attempts for THIS message (the shared
        // circuit breaker can add probe attempts from other endpoints' deliveries).
        wireMock.LogEntries
            .Count(entry => entry.RequestMessage.Body is not null && entry.RequestMessage.Body.Contains(payment.Id.ToString()))
            .Should().BeGreaterThanOrEqualTo(5, "at least the five recorded attempts for this message");
    }
}