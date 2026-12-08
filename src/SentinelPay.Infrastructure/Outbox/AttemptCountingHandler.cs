using System.Globalization;

namespace SentinelPay.Infrastructure.Outbox;

/// <summary>Per-request delivery attempt counter.</summary>
public sealed class AttemptCounter
{
    public int Attempts { get; set; }
}

/// <summary>
/// Counts every HTTP attempt of a delivery. Used as the PRIMARY handler of the webhook
/// HttpClient, so it sits inside the resilience pipeline and the counter is re-executed on
/// every retry — making <see cref="AttemptCounter.Attempts"/> honest (one increment per
/// real HTTP attempt). Also mirrors the count into an <c>X-Delivery-Attempt</c> header.
/// </summary>
public sealed class AttemptCountingHandler(HttpMessageHandler innerHandler) : DelegatingHandler(innerHandler)
{
    public static readonly HttpRequestOptionsKey<AttemptCounter> CounterKey = new("SentinelPay.AttemptCounter");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.Options.TryGetValue(CounterKey, out var counter))
        {
            counter = new AttemptCounter();
            request.Options.Set(CounterKey, counter);
        }

        counter.Attempts++;
        request.Headers.TryAddWithoutValidation("X-Delivery-Attempt", counter.Attempts.ToString(CultureInfo.InvariantCulture));
        return base.SendAsync(request, cancellationToken);
    }
}