using System;

namespace Resilite;

public static class FallbackExtensions
{
    public static Task<T> Fallback<T>(
        this Task<T> task,
        T fallbackValue,
        Func<Exception, bool>? shouldHandle = null,
        CancellationToken cancellationToken = default)
    {
        return task.FallbackAsync(
            (_, _) => Task.FromResult(fallbackValue),
            shouldHandle,
            cancellationToken);
    }

    public static async Task<T> FallbackAsync<T>(
        this Task<T> task,
        Func<Exception, CancellationToken, Task<T>> fallbackAction,
        Func<Exception, bool>? shouldHandle = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        ArgumentNullException.ThrowIfNull(fallbackAction);

        try
        {
            return await task.ConfigureAwait(false);
        }
        catch (Exception ex)
            when (!cancellationToken.IsCancellationRequested &&
                  ex is not OperationCanceledException &&
                  (shouldHandle?.Invoke(ex) ?? true))
        {
            cancellationToken.ThrowIfCancellationRequested();

            return await fallbackAction(ex, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
