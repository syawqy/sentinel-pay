using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SentinelPay.Application.Abstractions;
using SentinelPay.Application.Common;

namespace SentinelPay.Api.Common;

/// <summary>
/// Idempotency for <c>POST /api/payments</c>:
/// <list type="number">
/// <item>completed request → the stored response is replayed without re-execution;</item>
/// <item>in-flight lock (SETNX + 24 h TTL) serializes concurrent requests for the same key;
/// latecomers wait (bounded) for the winner's result and replay it;</item>
/// <item>same key with a different payload → <c>409 Conflict</c>.</item>
/// </list>
/// </summary>
public sealed class IdempotencyMiddleware(RequestDelegate next, IIdempotencyStore store)
{
    public const string HeaderName = "Idempotency-Key";
    public const string RequestHashItemKey = "SentinelPay.Idempotency.RequestHash";

    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);
    private const int InFlightPollIntervalMs = 100;
    private const int InFlightPollTimeoutMs = 10_000;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method) || !context.Request.Path.StartsWithSegments("/api/payments"))
        {
            await next(context);
            return;
        }

        var key = context.Request.Headers[HeaderName].ToString();
        if (string.IsNullOrWhiteSpace(key))
        {
            await WriteProblemAsync(context, StatusCodes.Status400BadRequest, "Missing Idempotency-Key",
                $"POST /api/payments requires the '{HeaderName}' header.");
            return;
        }

        context.Request.EnableBuffering();
        var body = await ReadBodyAsync(context.Request);
        var requestHash = RequestHasher.Hash(body);
        context.Items[RequestHashItemKey] = requestHash;

        var stored = await store.TryGetResultAsync(key, context.RequestAborted);
        if (stored is not null)
        {
            await ReplayOrConflictAsync(context, key, stored, requestHash);
            return;
        }

        if (!await store.TryAcquireLockAsync(key, Ttl, context.RequestAborted))
        {
            // Another request owns the key; wait (bounded) for its result and replay it.
            var raced = await WaitForResultAsync(key, context.RequestAborted);
            if (raced is not null)
            {
                await ReplayOrConflictAsync(context, key, raced, requestHash);
            }
            else
            {
                await WriteProblemAsync(context, StatusCodes.Status409Conflict, "Idempotency key in flight",
                    $"Another request with '{HeaderName}' = '{key}' is still being processed; retry shortly.");
            }

            return;
        }

        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context);
            var payload = buffer.ToArray();
            await store.StoreResultAsync(
                key,
                new StoredIdempotentResult(requestHash, context.Response.StatusCode, payload, context.Response.ContentType),
                Ttl,
                context.RequestAborted);
            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody);
        }
        finally
        {
            context.Response.Body = originalBody;
            await store.ReleaseLockAsync(key, CancellationToken.None);
        }
    }

    private async Task ReplayOrConflictAsync(HttpContext context, string key, StoredIdempotentResult stored, string requestHash)
    {
        if (!string.Equals(stored.RequestHash, requestHash, StringComparison.Ordinal))
        {
            await WriteProblemAsync(context, StatusCodes.Status409Conflict, "Idempotency conflict",
                $"The '{HeaderName}' '{key}' was already used with a different request payload.");
            return;
        }

        context.Response.StatusCode = stored.StatusCode;
        // The stored body is byte-identical on replay, so expose an explicit
        // signal for clients (the dashboard badges CREATED vs REPLAYED).
        context.Response.Headers["X-Idempotent-Replay"] = "true";
        if (!string.IsNullOrEmpty(stored.ContentType))
        {
            context.Response.ContentType = stored.ContentType;
        }

        await context.Response.Body.WriteAsync(stored.Body);
    }

    private async Task<StoredIdempotentResult?> WaitForResultAsync(string key, CancellationToken cancellationToken)
    {
        for (var waitedMs = 0; waitedMs < InFlightPollTimeoutMs; waitedMs += InFlightPollIntervalMs)
        {
            await Task.Delay(InFlightPollIntervalMs, cancellationToken);
            var result = await store.TryGetResultAsync(key, cancellationToken);
            if (result is not null)
            {
                return result;
            }
        }

        return null;
    }

    private static async Task WriteProblemAsync(HttpContext context, int statusCode, string title, string detail)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Type = $"https://sentinel.syawqy.my.id/problems/{title.ToLowerInvariant().Replace(' ', '-')}",
        };
        await context.Response.WriteAsJsonAsync(problem);
    }

    private static async Task<string> ReadBodyAsync(HttpRequest request)
    {
        request.Body.Position = 0;
        using var reader = new StreamReader(request.Body, Encoding.UTF8, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        request.Body.Position = 0;
        return body;
    }
}

public static class IdempotencyMiddlewareExtensions
{
    public static IApplicationBuilder UseIdempotency(this IApplicationBuilder builder) =>
        builder.UseMiddleware<IdempotencyMiddleware>();
}