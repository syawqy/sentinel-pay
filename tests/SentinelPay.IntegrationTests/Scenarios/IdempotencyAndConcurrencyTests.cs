using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SentinelPay.IntegrationTests.Infrastructure;
using Xunit;

namespace SentinelPay.IntegrationTests.Scenarios;

/// <summary>
/// Scenario 2 — concurrency & idempotency: 20 parallel requests with the same
/// Idempotency-Key produce exactly one transaction and identical responses; a different
/// payload under the same key conflicts; a missing key is rejected.
/// </summary>
[Collection("Scenarios")]
public sealed class IdempotencyAndConcurrencyTests(TestAppFactory factory) : IClassFixture<TestAppFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task TwentyParallelRequestsWithSameKey_CreateExactlyOnePaymentWithIdenticalResponses()
    {
        var idempotencyKey = $"conc-{Guid.NewGuid()}";
        var payload = new { amount = 99.99m, currency = "IDR", description = "concert ticket" };

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _client.PostPaymentAsync(idempotencyKey, payload)));

        responses.Should().OnlyContain(response => response.StatusCode == HttpStatusCode.Created);

        var bodies = await Task.WhenAll(responses.Select(response => response.Content.ReadAsStringAsync()));
        bodies.Distinct().Should().ContainSingle("every replay returns the original response byte-for-byte");

        await using var db = factory.CreateDbContext();
        var payments = await db.Payments.AsNoTracking()
            .Where(row => row.IdempotencyKey == idempotencyKey)
            .ToListAsync();
        payments.Should().ContainSingle("the unique idempotency key admits exactly one transaction");
    }

    [Fact]
    public async Task SameKeyWithDifferentPayload_Returns409Conflict()
    {
        var idempotencyKey = $"conflict-{Guid.NewGuid()}";
        var first = await _client.PostPaymentAsync(idempotencyKey, new { amount = 10m, currency = "USD" });
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await _client.PostPaymentAsync(idempotencyKey, new { amount = 11m, currency = "USD" });
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var problem = await second.Content.ReadFromJsonAsync<ProblemDetails>(TestJson.Options);
        problem!.Title.Should().Be("Idempotency conflict");
    }

    [Fact]
    public async Task MissingIdempotencyKey_Returns400()
    {
        var response = await _client.PostAsJsonAsync("/api/payments", new { amount = 5m, currency = "USD" });
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReplayedRequest_IsNotExecutedAgain()
    {
        var idempotencyKey = $"replay-{Guid.NewGuid()}";
        var payload = new { amount = 42m, currency = "EUR" };

        var first = await _client.PostPaymentAsync(idempotencyKey, payload);
        var firstBody = await first.Content.ReadAsStringAsync();

        var second = await _client.PostPaymentAsync(idempotencyKey, payload);
        var secondBody = await second.Content.ReadAsStringAsync();

        second.StatusCode.Should().Be(HttpStatusCode.Created);
        secondBody.Should().Be(firstBody);

        await using var db = factory.CreateDbContext();
        (await db.Payments.AsNoTracking().CountAsync(row => row.IdempotencyKey == idempotencyKey)).Should().Be(1);
    }
}