using System;
using System.Diagnostics;

namespace Resilite;

public sealed class CircuitBreakerPolicy : IResilienceStrategy
{
    private readonly object _syncLock = new();

    private readonly int _failureThreshold;
    private readonly TimeSpan _breakDuration;
    private readonly Func<Exception, bool> _shouldHandle;

    private long? _openedAtTimestamp;
    private int _failureCount;
    private long _circuitVersion;

    public CircuitBreakerPolicy(CircuitBreakerOptions options)
    {
        CircuitBreakerOptionsValidator.Validate(options);

        _failureThreshold = options.FailureThreshold;

        _breakDuration = options.BreakDuration;

        _shouldHandle = options.ShouldHandle;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        cancellationToken.ThrowIfCancellationRequested();

        var version = EnsureClosed();

        try
        {
            var result = await action(cancellationToken)
                .ConfigureAwait(false);

            OnSuccess(version);

            return result;
        }
        catch (Exception ex)
            when (!cancellationToken.IsCancellationRequested &&
                  ex is not OperationCanceledException &&
                  _shouldHandle(ex))
        {
            OnFailure(version);

            throw;
        }
    }

    private long EnsureClosed()
    {
        lock (_syncLock)
        {
            if (_openedAtTimestamp is long openedAt)
            {
                var elapsedTime = Stopwatch.GetElapsedTime(
                    openedAt);

                if (elapsedTime < _breakDuration)
                {
                    throw new BrokenCircuitException(
                        "Circuit is open. The request was blocked.");
                }

                _openedAtTimestamp = null;

                _failureCount = 0;

                _circuitVersion++;
            }

            return _circuitVersion;
        }
    }

    private void OnSuccess(long version)
    {
        lock (_syncLock)
        {
            if (version == _circuitVersion &&
                _openedAtTimestamp is null)
            {
                _failureCount = 0;
            }
        }
    }

    private void OnFailure(long version)
    {
        lock (_syncLock)
        {
            if (version != _circuitVersion ||
                _openedAtTimestamp is not null)
            {
                return;
            }

            if (++_failureCount >= _failureThreshold)
            {
                _openedAtTimestamp = Stopwatch.GetTimestamp();

                _circuitVersion++;
            }
        }
    }
}