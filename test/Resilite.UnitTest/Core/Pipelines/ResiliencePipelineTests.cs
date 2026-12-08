using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Resilite.UnitTest;

public sealed class ResiliencePipelineTests
{
    [Fact]
    public async Task ExecuteAsync_WhenNoStrategiesConfigured_ShouldExecuteAction()
    {
        // Arrange
        var sut = new ResiliencePipeline([]);

        // Act
        var result = await sut.ExecuteAsync(
            _ => Task.FromResult(42));

        // Assert
        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenNoStrategiesConfigured_ShouldPropagateException()
    {
        // Arrange
        var sut = new ResiliencePipeline([]);

        var expected = new InvalidOperationException("Failure.");

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync<int>(_ => throw expected);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        assertion.Which.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task ExecuteAsync_WithRetry_ShouldRetryHandledFailure()
    {
        // Arrange
        var sut = new ResiliencePipeline(
        [
            CreateRetryPolicy(maxRetryAttempts: 3)
        ]);

        var executionCount = 0;

        // Act
        var result = await sut.ExecuteAsync(_ =>
        {
            executionCount++;

            if (executionCount < 3)
            {
                throw new IOException();
            }

            return Task.FromResult(42);
        });

        // Assert
        result.Should().Be(42);

        executionCount.Should().Be(3);
    }

    [Fact]
    public async Task ExecuteAsync_WithTimeout_ShouldThrowResilienceTimeoutException()
    {
        // Arrange
        var sut = new ResiliencePipeline(
        [
            CreateTimeoutPolicy()
        ]);

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync<int>(async token =>
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);

                return 42;
            });

        // Assert
        await act.Should()
            .ThrowAsync<ResilienceTimeoutException>();
    }

    [Fact]
    public async Task ExecuteAsync_WithRetryAndTimeout_ShouldRetryAfterTimeout()
    {
        // Arrange
        var sut = new ResiliencePipeline(
        [
            CreateRetryPolicy(
                maxRetryAttempts: 3,
                shouldHandle: ex =>
                    ex is ResilienceTimeoutException),

            CreateTimeoutPolicy()
        ]);

        var executionCount = 0;

        // Act
        var result = await sut.ExecuteAsync(async token =>
        {
            executionCount++;

            if (executionCount <= 2)
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);
            }

            return 42;
        });

        // Assert
        result.Should().Be(42);

        executionCount.Should().Be(3);
    }

    [Fact]
    public async Task ExecuteAsync_WithRetryAndCircuitBreaker_ShouldCountExhaustedRetrySequenceAsSingleCircuitFailure()
    {
        // Arrange
        var sut = new ResiliencePipeline(
        [
            CreateCircuitBreakerPolicy(failureThreshold: 2),

            CreateRetryPolicy(maxRetryAttempts: 2)
        ]);

        var executionCount = 0;

        Func<Task> executeFailure = () =>
            sut.ExecuteAsync<int>(_ =>
            {
                executionCount++;

                throw new IOException();
            });

        // Act
        var firstException = await Record.ExceptionAsync(
            executeFailure);

        var countAfterFirstExecution = executionCount;

        var secondException = await Record.ExceptionAsync(
            executeFailure);

        var countAfterSecondExecution = executionCount;

        var thirdException = await Record.ExceptionAsync(
            executeFailure);

        // Assert
        firstException.Should().BeOfType<IOException>();

        secondException.Should().BeOfType<IOException>();

        thirdException.Should().BeOfType<BrokenCircuitException>();

        countAfterFirstExecution.Should().Be(3);

        countAfterSecondExecution.Should().Be(6);

        executionCount.Should().Be(6);
    }

    [Fact]
    public async Task ExecuteAsync_WhenRetryEventuallySucceeds_ShouldNotCountAsCircuitFailure()
    {
        // Arrange
        var sut = new ResiliencePipeline(
        [
            CreateCircuitBreakerPolicy(failureThreshold: 1),

            CreateRetryPolicy(maxRetryAttempts: 2)
        ]);

        var attempt = 0;

        // Act
        var firstResult = await sut.ExecuteAsync(_ =>
        {
            attempt++;

            if (attempt == 1)
            {
                throw new IOException();
            }

            return Task.FromResult(42);
        });

        var secondResult = await sut.ExecuteAsync(
            _ => Task.FromResult(100));

        // Assert
        firstResult.Should().Be(42);

        secondResult.Should().Be(100);

        attempt.Should().Be(2);
    }

    [Fact]
    public async Task ExecuteAsync_WithAllStrategies_ShouldRetryTimeoutAndEventuallySucceedWithoutOpeningCircuit()
    {
        // Arrange
        var sut = new ResiliencePipeline(
        [
            CreateCircuitBreakerPolicy(
                failureThreshold: 1,
                shouldHandle: ex =>
                    ex is ResilienceTimeoutException or IOException),

            CreateRetryPolicy(
                maxRetryAttempts: 2,
                shouldHandle: ex =>
                    ex is ResilienceTimeoutException),

            CreateTimeoutPolicy()
        ]);

        var attempt = 0;

        // Act
        var firstResult = await sut.ExecuteAsync(async token =>
        {
            attempt++;

            if (attempt == 1)
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);
            }

            return 42;
        });

        var secondResult = await sut.ExecuteAsync(
            _ => Task.FromResult(100));

        // Assert
        firstResult.Should().Be(42);

        secondResult.Should().Be(100);

        attempt.Should().Be(2);
    }

    [Fact]
    public async Task ExecuteAsync_WhenExternalCancellationOccurs_ShouldNotRetry()
    {
        // Arrange
        var sut = new ResiliencePipeline(
        [
            CreateRetryPolicy(
                maxRetryAttempts: 5,
                shouldHandle: _ => true),

            CreateTimeoutPolicy(
                timeout: TimeSpan.FromSeconds(30))
        ]);

        using var cts = new CancellationTokenSource();

        var executionCount = 0;

        var started = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var execution = sut.ExecuteAsync<int>(
            async token =>
            {
                executionCount++;

                started.TrySetResult(true);

                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);

                return 42;
            },
            cts.Token);

        await started.Task.WaitAsync(
            TimeSpan.FromSeconds(5));

        cts.Cancel();

        Func<Task> act = () => execution;

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<OperationCanceledException>();

        assertion.Which.Should()
            .NotBeOfType<ResilienceTimeoutException>();

        executionCount.Should().Be(1);
    }

    [Fact]
    public async Task ExecuteAsync_NonGenericOverload_ShouldExecuteAction()
    {
        // Arrange
        var sut = new ResiliencePipeline([]);

        var action = Substitute.For<
            Func<CancellationToken, Task>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        // Act
        await sut.ExecuteAsync(action);

        // Assert
        await action.Received(1)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_NonGenericOverload_ShouldPropagateException()
    {
        // Arrange
        var sut = new ResiliencePipeline([]);

        var expected = new InvalidOperationException("Failure.");

        Func<CancellationToken, Task> action =
            _ => Task.FromException(expected);

        // Act
        Func<Task> act = () => sut.ExecuteAsync(action);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        assertion.Which.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task ExecuteAsync_WithCustomStrategy_ShouldExecuteStrategy()
    {
        // Arrange
        var strategy = Substitute.For<IResilienceStrategy>();

        strategy.ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var action = call.Arg<
                    Func<CancellationToken, Task<int>>>();

                var token = call.Arg<CancellationToken>();

                return action(token);
            });

        var sut = new ResiliencePipeline([strategy]);

        // Act
        var result = await sut.ExecuteAsync(
            _ => Task.FromResult(42));

        // Assert
        result.Should().Be(42);

        await strategy.Received(1)
            .ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WithCancellationToken_ShouldForwardTokenToStrategy()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        var strategy = Substitute.For<IResilienceStrategy>();

        strategy.ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(42));

        var sut = new ResiliencePipeline([strategy]);

        // Act
        var result = await sut.ExecuteAsync(
            _ => Task.FromResult(42),
            cts.Token);

        // Assert
        result.Should().Be(42);

        await strategy.Received(1)
            .ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                cts.Token);
    }

    [Fact]
    public async Task ExecuteAsync_WithMultipleStrategies_ShouldExecuteInConfiguredOrder()
    {
        // Arrange
        var executionOrder = new List<string>();

        var first = CreateRecordingStrategy(
            "First",
            executionOrder);

        var second = CreateRecordingStrategy(
            "Second",
            executionOrder);

        var third = CreateRecordingStrategy(
            "Third",
            executionOrder);

        var sut = new ResiliencePipeline(
        [
            first,
            second,
            third
        ]);

        // Act
        var result = await sut.ExecuteAsync(_ =>
        {
            executionOrder.Add("Action");

            return Task.FromResult(42);
        });

        // Assert
        result.Should().Be(42);

        executionOrder.Should().Equal(
            "First:Before",
            "Second:Before",
            "Third:Before",
            "Action",
            "Third:After",
            "Second:After",
            "First:After");
    }

    [Fact]
    public async Task ExecuteAsync_WhenStrategyThrows_ShouldNotExecuteRemainingStrategies()
    {
        // Arrange
        var expected = new InvalidOperationException("Failure.");

        var first = Substitute.For<IResilienceStrategy>();

        var second = Substitute.For<IResilienceStrategy>();

        first.ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromException<int>(expected));

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        var sut = new ResiliencePipeline(
        [
            first,
            second
        ]);

        // Act
        Func<Task> act = () => sut.ExecuteAsync(action);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        assertion.Which.Should().BeSameAs(expected);

        await second.DidNotReceive()
            .ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>());

        await action.DidNotReceive()
            .Invoke(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenSourceCollectionChanges_ShouldPreserveStrategies()
    {
        // Arrange
        var executionOrder = new List<string>();

        var strategy = CreateRecordingStrategy(
            "Original",
            executionOrder);

        var strategies = new List<IResilienceStrategy>
        {
            strategy
        };

        var sut = new ResiliencePipeline(strategies);

        strategies.Clear();

        // Act
        var result = await sut.ExecuteAsync(
            _ => Task.FromResult(42));

        // Assert
        result.Should().Be(42);

        executionOrder.Should().Equal(
            "Original:Before",
            "Original:After");
    }

    [Fact]
    public void Constructor_WhenStrategiesIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        IEnumerable<IResilienceStrategy> strategies = null!;

        // Act
        Action act = () => new ResiliencePipeline(strategies);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("strategies");
    }

    [Fact]
    public void Constructor_WhenStrategyIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        IResilienceStrategy[] strategies = [null!];

        // Act
        Action act = () => new ResiliencePipeline(strategies);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>();
    }

    private static RetryPolicy CreateRetryPolicy(
        int maxRetryAttempts,
        Func<Exception, bool>? shouldHandle = null)
    {
        return new RetryPolicy(
            new RetryOptions
            {
                MaxRetryAttempts = maxRetryAttempts,

                Delay = TimeSpan.FromMilliseconds(1),

                MinDelay = TimeSpan.FromMilliseconds(1),

                MaxDelay = TimeSpan.FromMilliseconds(10),

                UseExponentialBackoff = false,

                Jitter = JitterMode.None,

                ShouldHandle = shouldHandle
                    ?? (ex => ex is IOException)
            });
    }

    private static TimeoutPolicy CreateTimeoutPolicy(
        TimeSpan? timeout = null)
    {
        return new TimeoutPolicy(
            new TimeoutOptions
            {
                Timeout = timeout
                    ?? TimeSpan.FromMilliseconds(50)
            });
    }

    private static CircuitBreakerPolicy CreateCircuitBreakerPolicy(
        int failureThreshold,
        Func<Exception, bool>? shouldHandle = null)
    {
        return new CircuitBreakerPolicy(
            new CircuitBreakerOptions
            {
                FailureThreshold = failureThreshold,

                BreakDuration = TimeSpan.FromMinutes(1),

                ShouldHandle = shouldHandle
                    ?? (ex => ex is IOException)
            });
    }

    private static IResilienceStrategy CreateRecordingStrategy(
        string name,
        List<string> executionOrder)
    {
        var strategy = Substitute.For<IResilienceStrategy>();

        strategy.ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                var action = call.Arg<
                    Func<CancellationToken, Task<int>>>();

                var token = call.Arg<CancellationToken>();

                executionOrder.Add($"{name}:Before");

                var result = await action(token);

                executionOrder.Add($"{name}:After");

                return result;
            });

        return strategy;
    }
}