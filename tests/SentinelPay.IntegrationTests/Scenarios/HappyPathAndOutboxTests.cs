using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SentinelPay.Application.Payments;
using SentinelPay.Application.Webhooks;
using WireMock.RequestBuilders;
using WireMock.Server;
using SentinelPay.Domain.Enums;
using SentinelPay.IntegrationTests.Infrastructure;
using Xunit;

namespace SentinelPay.IntegrationTests.Scenarios;

/// <summary>
/// Scenario 1 — happy path + outbox: POST /api/payments returns 201 and leaves a Payments row
/// plus an OutboxMessages row. Both are written in ONE SaveChanges (transactional outbox).
/// </summary>
[Collection("Scenarios")]
public sealed class HappyPathAndOutboxTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task CreatePayment_WritesPaymentRowAndOutboxRow()
    {
        // A registered webhook endpoint makes the event fan out into the outbox. The endpoint
        // answers 200 so its deliveries succeed — a permanently failing endpoint elsewhere in
        // the suite would otherwise keep the shared circuit breaker open.
        using var wireMock = WireMockServer.Start();
        wireMock.Given(Request.Create().UsingPost().WithPath("/hook")).ThenRespondWithStatusCode(200);
        var webhookResponse = await _client.PostAsJsonAsync("/api/webhooks", new { url = $"{wireMock.Url}/hook", secret = "whsec_happy_path_1" });
        var endpoint = await webhookResponse.Content.ReadFromJsonAsync<WebhookEndpointResponse>(TestJson.Options);
        endpoint.Should().NotBeNull();

        var idempotencyKey = $"happy-{Guid.NewGuid()}";
        var response = await _client.PostPaymentAsync(idempotencyKey, new { amount = 250.50m, currency = "USD", description = "order-123" });

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var payment = await response.Content.ReadFromJsonAsync<PaymentResponse>(TestJson.Options);
        payment.Should().NotBeNull();
        payment!.Status.Should().Be("Succeeded");
        payment.Amount.Should().Be(250.50m);
        payment.Currency.Should().Be("USD");
        payment.IdempotencyKey.Should().Be(idempotencyKey);

        await using (var db = factory.CreateDbContext())
        {
            var paymentRow = await db.Payments.AsNoTracking().SingleAsync(row => row.Id == payment.Id);
            paymentRow.Status.Should().Be(PaymentStatus.Succeeded);
            paymentRow.IdempotencyKey.Should().Be(idempotencyKey);
            paymentRow.RequestHash.Should().HaveLength(64);
        }

        await using (var db = factory.CreateDbContext())
        {
            var outboxRows = await db.OutboxMessages.AsNoTracking()
                .Where(row => row.AggregateId == payment.Id)
                .ToListAsync();

            // Parallel test classes may register other endpoints; scope to ours.
            outboxRows.Should().NotBeEmpty();
            outboxRows.Should().OnlyContain(row => row.EventType == "PaymentSucceeded");

            var row = outboxRows.Single(outbox => outbox.WebhookEndpointId == endpoint!.Id);
            row.Payload.Should().Contain("order-123");
            row.OriginTraceId.Should().NotBeNullOrEmpty("the outbox worker continues the originating trace");
        }
    }
}