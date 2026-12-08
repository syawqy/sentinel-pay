using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SentinelPay.Infrastructure.Persistence;

namespace SentinelPay.IntegrationTests.Infrastructure;

/// <summary>
/// Hosts the real API (<see cref="Program"/>) against the shared Testcontainers PostgreSQL +
/// Redis, with the outbox worker sped up for tests. Each test class gets its own app instance;
/// the containers (and therefore the database) are shared, so tests scope their assertions by
/// idempotency key / payment id instead of truncating.
/// </summary>
public sealed class TestAppFactory : WebApplicationFactory<Program>
{
    private TestInfrastructure _infrastructure = null!;

    public TestInfrastructure Infrastructure => _infrastructure;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _infrastructure = SharedTestInfrastructure.InstanceAsync().GetAwaiter().GetResult();
        builder.UseEnvironment("Testing");

        // Environment variables are read by WebApplication.CreateBuilder after appsettings.json,
        // so they reliably win: container connection strings + a sped-up outbox worker for tests.
        foreach (var (key, value) in TestEnvironmentOverrides)
        {
            Environment.SetEnvironmentVariable(key, value);
        }
    }

    private Dictionary<string, string> TestEnvironmentOverrides => new()
    {
        ["ConnectionStrings__Postgres"] = _infrastructure.PostgresConnectionString,
        ["Redis__ConnectionString"] = _infrastructure.RedisConnectionString,
        ["Outbox__PollIntervalMs"] = "100",
        ["Outbox__BatchSize"] = "10",
        ["Outbox__MaxAttempts"] = "5",
        ["Outbox__PerAttemptTimeoutSeconds"] = "5",
        ["Outbox__RetryBaseDelayMs"] = "20",
        ["Outbox__RetryMaxDelayMs"] = "200",
        ["OpenTelemetry__Console"] = "false",
    };

    /// <summary>Fresh DbContext for direct database assertions.</summary>
    public PaymentDbContext CreateDbContext()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    }
}