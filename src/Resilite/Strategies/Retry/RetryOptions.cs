using System;

namespace Resilite;

public sealed class RetryOptions
{
    public int MaxRetryAttempts { get; set; } = 3;

    public TimeSpan Delay { get; set; }
        = TimeSpan.FromSeconds(1);

    public TimeSpan MaxDelay { get; set; }
        = TimeSpan.FromSeconds(30);

    public TimeSpan MinDelay { get; set; }
        = TimeSpan.FromMilliseconds(20);

    public JitterMode Jitter { get; set; } = JitterMode.None;

    public bool UseExponentialBackoff { get; set; } = true;

    public Func<Exception, bool> ShouldHandle { get; set; }
        = DefaultExceptionPredicates.ShouldHandle;
}