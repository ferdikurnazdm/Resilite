using System;

namespace Resilite;

public sealed class CircuitBreakerOptions
{
    public int FailureThreshold { get; set; } = 3;

    public TimeSpan BreakDuration { get; set; }
        = TimeSpan.FromSeconds(30);

    public Func<Exception, bool> ShouldHandle { get; set; }
        = DefaultExceptionPredicates.ShouldHandle;
}