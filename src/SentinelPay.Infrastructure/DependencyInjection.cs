using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;
using SentinelPay.Application.Abstractions;
using SentinelPay.Infrastructure.Idempotency;
using SentinelPay.Infrastructure.Outbox;
using SentinelPay.Infrastructure.Persistence;
using SentinelPay.Infrastructure.Repositories;
using StackExchange.Redis;

namespace SentinelPay.Infrastructure;

/// <summary>Composition root for the infrastructure layer.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var postgresConnectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres is not configured.");

        services.AddDbContext<PaymentDbContext>(options => options.UseNpgsql(postgresConnectionString));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<PaymentDbContext>());
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IWebhookEndpointRepository, WebhookEndpointRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();

        var redisConnectionString = configuration["Redis:ConnectionString"] ?? "localhost:6379,abortConnect=false";
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));
        services.AddSingleton<IIdempotencyStore, RedisIdempotencyStore>();

        services.Configure<OutboxWorkerOptions>(configuration.GetSection(OutboxWorkerOptions.SectionName));
        var outboxOptions = configuration.GetSection(OutboxWorkerOptions.SectionName).Get<OutboxWorkerOptions>() ?? new OutboxWorkerOptions();

        // The named "webhook" client owns the delivery pipeline (Polly v8 via
        // Microsoft.Extensions.Http.Resilience): retry with exponential backoff + jitter,
        // per-attempt timeout, circuit breaker. The client timeout is disabled so the
        // pipeline's own timeouts govern. AttemptCountingHandler is registered as the
        // PRIMARY handler, i.e. inside the resilience pipeline, so it observes every retry
        // attempt and the recorded AttemptCount stays honest.
        services
            .AddHttpClient(WebhookDispatcher.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new AttemptCountingHandler(new SocketsHttpHandler()))
            .AddResilienceHandler(WebhookDispatcher.HttpClientName, builder => ConfigureResiliencePipeline(builder, outboxOptions));

        services.AddScoped<IWebhookDispatcher, WebhookDispatcher>();
        services.AddHostedService<OutboxWorker>();

        return services;
    }

    private static void ConfigureResiliencePipeline(ResiliencePipelineBuilder<HttpResponseMessage> builder, OutboxWorkerOptions options)
    {
        builder
            .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
            {
                ShouldHandle = TransientPredicate(),
                MaxRetryAttempts = Math.Max(options.MaxAttempts - 1, 0),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(Math.Max(options.RetryBaseDelayMs, 1)),
                MaxDelay = TimeSpan.FromMilliseconds(Math.Max(options.RetryMaxDelayMs, 1)),
            })
            .AddTimeout(TimeSpan.FromSeconds(Math.Max(options.PerAttemptTimeoutSeconds, 1)))
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions<HttpResponseMessage>
            {
                ShouldHandle = TransientPredicate(),
                SamplingDuration = TimeSpan.FromSeconds(30),
                MinimumThroughput = 20,
                FailureRatio = 0.7,
                BreakDuration = TimeSpan.FromSeconds(5),
            });
    }

    private static PredicateBuilder<HttpResponseMessage> TransientPredicate() =>
        new PredicateBuilder<HttpResponseMessage>()
            .Handle<HttpRequestException>()
            .Handle<TimeoutException>()
            .HandleResult(response => (int)response.StatusCode >= 500);
}