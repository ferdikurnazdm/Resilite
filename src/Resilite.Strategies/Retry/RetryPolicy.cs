namespace Resilite;

public sealed partial class RetryPolicy : IResilienceStrategy
{
    private readonly RetryOptions _options;

    public RetryPolicy(RetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        RetryOptionsValidator.Validate(options);

        _options = options;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);

        var attempt = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            attempt++;

            try
            {
                return await action(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
                when (attempt <= _options.MaxRetryAttempts &&
                      !cancellationToken.IsCancellationRequested &&
                      ex is not OperationCanceledException &&
                      _options.ShouldHandle(ex))
            {
                var delayTime = CalculateDelayTime(attempt);

                await Task.Delay(delayTime, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
    }
}
