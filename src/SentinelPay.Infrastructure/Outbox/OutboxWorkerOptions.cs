namespace SentinelPay.Infrastructure.Outbox;

/// <summary>Configuration of the outbox worker and its delivery pipeline (section <c>Outbox</c>).</summary>
public sealed class OutboxWorkerOptions
{
    public const string SectionName = "Outbox";

    /// <summary>Delay between outbox polls, in milliseconds.</summary>
    public int PollIntervalMs { get; set; } = 1000;

    /// <summary>Maximum outbox messages claimed per poll.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>Total delivery attempts per message before it is dead-lettered.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>Per-attempt HTTP timeout, in seconds.</summary>
    public int PerAttemptTimeoutSeconds { get; set; } = 10;

    /// <summary>Initial retry delay (exponential backoff base), in milliseconds.</summary>
    public int RetryBaseDelayMs { get; set; } = 250;

    /// <summary>Ceiling for a single retry delay, in milliseconds.</summary>
    public int RetryMaxDelayMs { get; set; } = 5000;
}