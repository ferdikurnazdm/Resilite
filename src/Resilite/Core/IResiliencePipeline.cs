using System;

namespace Resilite;

public interface IResiliencePipeline
{
    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action, 
        CancellationToken cancellationToken);

    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action);

    Task ExecuteAsync(
        Func<CancellationToken, Task> action, 
        CancellationToken cancellationToken);

    Task ExecuteAsync(
        Func<CancellationToken, Task> action);
}
