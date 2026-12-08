using System;

namespace Resilite;

public sealed class TimeoutPolicy : IResilienceStrategy
{
    private readonly TimeSpan _timeout;

    public TimeoutPolicy(TimeoutOptions options)
    {
        TimeoutOptionsValidator.Validate(options);

        _timeout = options.Timeout;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken externalToken)
    {
        ArgumentNullException.ThrowIfNull(action);

        externalToken.ThrowIfCancellationRequested();

        using var timeoutSource =
            new CancellationTokenSource(_timeout);

        using var linkedSource =
            CancellationTokenSource.CreateLinkedTokenSource(
                externalToken,
                timeoutSource.Token);

        try
        {
            return await action(linkedSource.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
            when (timeoutSource.IsCancellationRequested &&
                  !externalToken.IsCancellationRequested)
        {
            throw new ResilienceTimeoutException(
                _timeout,
                innerException: ex);
        }
    }
}
