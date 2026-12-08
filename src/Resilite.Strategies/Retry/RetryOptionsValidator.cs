using System;

namespace Resilite;

internal static class RetryOptionsValidator
{
    public static void Validate(RetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.MaxRetryAttempts < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.MaxRetryAttempts),
                options.MaxRetryAttempts,
                "Maximum retry attempts must be greater than or equal to zero.");
        }

        if (options.Delay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.Delay),
                options.Delay,
                "Delay must be greater than zero.");
        }

        if (options.MaxDelay < options.Delay)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options.MaxDelay),
                options.MaxDelay,
                "MaxDelay must be greater than or equal to Delay.");
        }

        ArgumentNullException.ThrowIfNull(options.ShouldHandle);
    }
}
