using System.Collections.Concurrent;

namespace SentinelPay.Api.Common;

/// <summary>One delivery received by the built-in sandbox receiver.</summary>
public sealed record SandboxDelivery(DateTime ReceivedAtUtc, string Body, string? Signature, bool SignatureValid, string? ContentType);

/// <summary>Bounded in-memory inbox of sandbox deliveries (newest first when read).</summary>
public sealed class SandboxDeliveryLog
{
    private const int Capacity = 200;
    private readonly ConcurrentQueue<SandboxDelivery> _deliveries = new();

    public void Add(SandboxDelivery delivery)
    {
        _deliveries.Enqueue(delivery);
        while (_deliveries.Count > Capacity && _deliveries.TryDequeue(out _))
        {
            // Drop the oldest delivery to keep the inbox bounded.
        }
    }

    public IReadOnlyList<SandboxDelivery> Recent(int count) =>
        _deliveries.Reverse().Take(Math.Clamp(count, 1, Capacity)).ToArray();
}