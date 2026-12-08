using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace SentinelPay.IntegrationTests.Infrastructure;

/// <summary>
/// PostgreSQL + Redis containers for the integration tests — real infrastructure, no mocks.
/// Started once per test run and shared by every test class via <see cref="SharedTestInfrastructure"/>.
/// </summary>
public sealed class TestInfrastructure : IAsyncLifetime
{
    public PostgreSqlContainer Postgres { get; } = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public RedisContainer Redis { get; } = new RedisBuilder("redis:7-alpine").Build();

    public string PostgresConnectionString => Postgres.GetConnectionString();

    public string RedisConnectionString => $"{Redis.Hostname}:{Redis.GetMappedPublicPort(6379)}";

    public async Task InitializeAsync()
    {
        await Postgres.StartAsync();
        await Redis.StartAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;
}

/// <summary>Lazily starts the shared containers exactly once, even when test classes run in parallel.</summary>
public static class SharedTestInfrastructure
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static TestInfrastructure? _instance;

    public static async Task<TestInfrastructure> InstanceAsync()
    {
        if (_instance is not null)
        {
            return _instance;
        }

        await Gate.WaitAsync();
        try
        {
            if (_instance is null)
            {
                var instance = new TestInfrastructure();
                await instance.InitializeAsync();
                _instance = instance;
            }
        }
        finally
        {
            Gate.Release();
        }

        return _instance;
    }
}