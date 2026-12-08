namespace SentinelPay.Application.Abstractions;

/// <summary>A completed idempotent request, stored for replay.</summary>
/// <param name="RequestHash">SHA-256 (hex) of the original request payload.</param>
/// <param name="StatusCode">HTTP status of the original response.</param>
/// <param name="Body">Raw response body bytes.</param>
/// <param name="ContentType">Response content type, if any.</param>
public sealed record StoredIdempotentResult(string RequestHash, int StatusCode, byte[] Body, string? ContentType);

/// <summary>
/// Redis-backed idempotency store: an in-flight lock (SETNX + TTL) that serializes
/// concurrent requests for the same key, plus the stored response for replay.
/// </summary>
public interface IIdempotencyStore
{
    /// <summary>Returns the stored response for a completed request, or null.</summary>
    Task<StoredIdempotentResult?> TryGetResultAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Tries to take the in-flight lock for <paramref name="key"/> (SETNX + TTL). True when acquired.</summary>
    Task<bool> TryAcquireLockAsync(string key, TimeSpan ttl, CancellationToken cancellationToken = default);

    Task ReleaseLockAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Stores the response of a completed request for later replay.</summary>
    Task StoreResultAsync(string key, StoredIdempotentResult result, TimeSpan ttl, CancellationToken cancellationToken = default);
}