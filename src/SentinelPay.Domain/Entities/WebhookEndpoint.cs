namespace SentinelPay.Domain.Entities;

/// <summary>
/// A registered webhook receiver. Every active endpoint gets its own outbox message
/// per domain event, signed with its own <see cref="Secret"/>.
/// </summary>
public class WebhookEndpoint
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Url { get; set; } = null!;

    /// <summary>Shared secret used for the HMAC-SHA256 <c>X-Signature</c> header.</summary>
    public string Secret { get; set; } = null!;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }
}