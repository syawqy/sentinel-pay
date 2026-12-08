using System.Text.Json;
using Microsoft.Extensions.Logging;
using SentinelPay.Application.Abstractions;
using StackExchange.Redis;

namespace SentinelPay.Infrastructure.Idempotency;

/// <summary>
/// Redis-backed idempotency store. Two keys per client key:
/// <list type="bullet">
/// <item><description><c>sentinel:idempotency:lock:{key}</c> — SETNX in-flight lock (24 h TTL)
/// that serializes concurrent requests for the same key.</description></item>
/// <item><description><c>sentinel:idempotency:result:{key}</c> — the stored response (24 h TTL)
/// replayed to later requests without re-execution.</description></item>
/// </list>
/// PostgreSQL remains the source of truth (unique <c>idempotency_key</c>); Redis only speeds
/// up the common path, so a Redis flush degrades to the database replay path instead of breaking.
/// </summary>
public sealed class RedisIdempotencyStore(IConnectionMultiplexer connection, ILogger<RedisIdempotencyStore> logger) : IIdempotencyStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<StoredIdempotentResult?> TryGetResultAsync(string key, CancellationToken cancellationToken = default)
    {
        var stored = await connection.GetDatabase().StringGetAsync(ResultKey(key));
        if (stored.IsNullOrEmpty)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<StoredIdempotentResult>((string)stored, JsonOptions);
        }
        catch (JsonException)
        {
            logger.LogWarning("Idempotency result for key '{Key}' was unreadable; treating it as a cache miss.", key);
            return null;
        }
    }

    public async Task<bool> TryAcquireLockAsync(string key, TimeSpan ttl, CancellationToken cancellationToken = default) =>
        await connection.GetDatabase().StringSetAsync(LockKey(key), "locked", ttl, When.NotExists);

    public async Task ReleaseLockAsync(string key, CancellationToken cancellationToken = default) =>
        await connection.GetDatabase().KeyDeleteAsync(LockKey(key));

    public async Task StoreResultAsync(string key, StoredIdempotentResult result, TimeSpan ttl, CancellationToken cancellationToken = default) =>
        await connection.GetDatabase().StringSetAsync(ResultKey(key), JsonSerializer.Serialize(result, JsonOptions), ttl);

    private static string ResultKey(string key) => $"sentinel:idempotency:result:{key}";

    private static string LockKey(string key) => $"sentinel:idempotency:lock:{key}";
}