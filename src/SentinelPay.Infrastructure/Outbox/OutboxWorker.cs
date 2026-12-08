using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SentinelPay.Application.Abstractions;
using SentinelPay.Domain.Entities;

namespace SentinelPay.Infrastructure.Outbox;

/// <summary>
/// Background worker that periodically claims pending outbox messages
/// (<c>SELECT ... FOR UPDATE SKIP LOCKED</c>, safe across instances) and delivers them
/// through the resilient webhook client. A custom ActivitySource
/// (<see cref="ActivitySourceName"/>") continues the trace of the request that created each
/// message, so one distributed trace covers <c>POST /api/payments</c> through webhook delivery.
/// </summary>
public sealed class OutboxWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboxWorkerOptions> options,
    ILogger<OutboxWorker> logger) : BackgroundService
{
    public const string ActivitySourceName = "SentinelPay.Outbox";

    private static readonly ActivitySource ActivitySource = new(ActivitySourceName);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        logger.LogInformation(
            "Outbox worker started: polling every {PollInterval} ms, batch size {BatchSize}, dead-lettering after {MaxAttempts} attempts.",
            settings.PollIntervalMs,
            settings.BatchSize,
            settings.MaxAttempts);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
                var dispatcher = scope.ServiceProvider.GetRequiredService<IWebhookDispatcher>();

                var delivered = await outbox.ProcessPendingBatchAsync(
                    (message, endpoint, cancellationToken) => DeliverAsync(message, endpoint, dispatcher, cancellationToken),
                    settings.BatchSize,
                    settings.MaxAttempts,
                    stoppingToken);

                if (delivered > 0)
                {
                    logger.LogInformation("Outbox worker delivered {Delivered} message(s).", delivered);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox worker iteration failed.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(settings.PollIntervalMs, 50)), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private static async Task<DeliveryOutcome> DeliverAsync(
        OutboxMessage message,
        WebhookEndpoint? endpoint,
        IWebhookDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        using var activity = StartDeliveryActivity(message, endpoint);
        var outcome = await dispatcher.DeliverAsync(message, endpoint, cancellationToken);

        if (activity is not null)
        {
            activity.SetTag("sentinel.outcome", outcome.Success ? "delivered" : "failed");
            activity.SetTag("sentinel.outbox.attempts", outcome.Attempts);
            if (!outcome.Success && outcome.Error is { } error)
            {
                activity.SetTag("sentinel.outbox.error", error);
            }
        }

        return outcome;
    }

    /// <summary>
    /// Starts a delivery activity that joins the trace of the request which created the
    /// outbox message (origin trace/span ids are stored on the row), so the payment request
    /// and the webhook delivery appear in one distributed trace.
    /// </summary>
    private static Activity? StartDeliveryActivity(OutboxMessage message, WebhookEndpoint? endpoint)
    {
        var parent = default(ActivityContext);
        if (TryCreateRemoteContext(message.OriginTraceId, message.OriginSpanId, out var remote))
        {
            parent = remote;
        }

        var activity = ActivitySource.StartActivity("outbox.deliver", ActivityKind.Client, parent);
        if (activity is not null)
        {
            activity.SetTag("sentinel.outbox.message_id", message.Id.ToString());
            activity.SetTag("sentinel.outbox.aggregate_id", message.AggregateId.ToString());
            activity.SetTag("sentinel.outbox.event_type", message.EventType);
            activity.SetTag("sentinel.outbox.endpoint_url", endpoint?.Url);
        }

        return activity;
    }

    private static bool TryCreateRemoteContext(string? traceId, string? spanId, out ActivityContext context)
    {
        context = default;
        if (string.IsNullOrEmpty(traceId) || string.IsNullOrEmpty(spanId))
        {
            return false;
        }

        try
        {
            var trace = ActivityTraceId.CreateFromString(traceId.AsSpan());
            var span = ActivitySpanId.CreateFromString(spanId.AsSpan());
            if (trace == default || span == default)
            {
                return false;
            }

            context = new ActivityContext(trace, span, ActivityTraceFlags.Recorded, isRemote: true);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}