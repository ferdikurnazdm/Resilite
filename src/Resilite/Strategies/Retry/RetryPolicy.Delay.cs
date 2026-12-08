using System;

namespace Resilite;

public sealed partial class RetryPolicy
{
    private TimeSpan CalculateDelayTime(int attempt)
    {
        var delay = _options.Delay.TotalMilliseconds;

        if (_options.UseExponentialBackoff)
        {
            delay *= Math.Pow(2, attempt - 1);
        }

        delay = Math.Min(
            delay,
            _options.MaxDelay.TotalMilliseconds);

        delay = _options.Jitter switch
        {
            JitterMode.Equal =>
                delay / 2 + Random.Shared.NextDouble() * delay / 2,

            JitterMode.Full =>
                Random.Shared.NextDouble() * delay,

            _ => delay
        };

        delay = Math.Clamp(
            delay,
            _options.MinDelay.TotalMilliseconds,
            _options.MaxDelay.TotalMilliseconds);

        return TimeSpan.FromMilliseconds(delay);
    }
}
