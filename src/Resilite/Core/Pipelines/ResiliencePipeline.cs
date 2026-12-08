using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Resilite;

public sealed class ResiliencePipeline : IResiliencePipeline
{
    private readonly IResilienceStrategy[] _strategies;

    public ResiliencePipeline(
        IEnumerable<IResilienceStrategy> strategies)
    {
        ArgumentNullException.ThrowIfNull(strategies);

        _strategies = strategies.ToArray();

        foreach (var strategy in _strategies)
        {
            ArgumentNullException.ThrowIfNull(strategy);
        }
    }

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);

        var currentAction = action;

        for (var i = _strategies.Length - 1; i >= 0; i--)
        {
            var strategy = _strategies[i];

            var nextAction = currentAction;

            currentAction = ct =>
                strategy.ExecuteAsync(
                    nextAction, ct);
        }

        return await currentAction(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task ExecuteAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);

        await ExecuteAsync(async ct =>
        {
            await action(ct).ConfigureAwait(false);

            return true;

        }, cancellationToken).ConfigureAwait(false);
    }

    public Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action)
    {
        return ExecuteAsync(
            action,
            CancellationToken.None);
    }

    public Task ExecuteAsync(
        Func<CancellationToken, Task> action)
    {
        return ExecuteAsync(
            action,
            CancellationToken.None);
    }
}