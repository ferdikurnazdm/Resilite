using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Resilite.UnitTest;

public sealed class ResiliencePipelineBuilderTests
{
    private static readonly TimeSpan TestTimeout =
        TimeSpan.FromSeconds(5);

    [Fact]
    public void AddTimeout_WhenConfigureIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        // Act
        Action act = () => sut.AddTimeout(null!);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("configure");
    }

    [Fact]
    public void AddRetry_WhenConfigureIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        // Act
        Action act = () => sut.AddRetry(null!);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("configure");
    }

    [Fact]
    public void AddCircuitBreaker_WhenConfigureIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        // Act
        Action act = () => sut.AddCircuitBreaker(null!);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("configure");
    }

    [Fact]
    public void AddStrategy_WhenFactoryIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        // Act
        Action act = () => sut.AddStrategy(null!);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("strategyFactory");
    }

    [Fact]
    public void AddStrategy_ShouldReturnSameBuilderInstance()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var strategy = Substitute.For<IResilienceStrategy>();

        // Act
        var result = sut.AddStrategy(() => strategy);

        // Assert
        result.Should().BeSameAs(sut);
    }

    [Fact]
    public void AddStrategy_ShouldNotInvokeFactoryUntilBuild()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var factory = Substitute.For<
            Func<IResilienceStrategy>>();

        factory.Invoke()
            .Returns(Substitute.For<IResilienceStrategy>());

        // Act
        sut.AddStrategy(factory);

        // Assert
        factory.DidNotReceive().Invoke();
    }

    [Fact]
    public void Build_WhenNoStrategiesConfigured_ShouldReturnPipeline()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        // Act
        var result = sut.Build();

        // Assert
        result.Should().NotBeNull();

        result.Should()
            .BeOfType<ResiliencePipeline>();
    }

    [Fact]
    public async Task Build_WhenNoStrategiesConfigured_ShouldExecuteAction()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var pipeline = sut.Build();

        // Act
        var result = await pipeline.ExecuteAsync(
            _ => Task.FromResult(42));

        // Assert
        result.Should().Be(42);
    }

    [Fact]
    public void Build_WhenStrategyFactoryReturnsNull_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder()
            .AddStrategy(() => null!);

        // Act
        Action act = () => sut.Build();

        // Assert
        act.Should()
            .Throw<InvalidOperationException>()
            .WithMessage("Strategy factory returned null.");
    }

    [Fact]
    public void Build_WhenStrategyFactoryThrows_ShouldPropagateOriginalException()
    {
        // Arrange
        var expected = new InvalidOperationException(
            "Strategy creation failed.");

        var sut = new ResiliencePipelineBuilder()
            .AddStrategy(() => throw expected);

        // Act
        Action act = () => sut.Build();

        // Assert
        var assertion = act.Should()
            .Throw<InvalidOperationException>();

        assertion.Which.Should().BeSameAs(expected);
    }

    [Fact]
    public void Build_WhenStrategyIsRegistered_ShouldInvokeFactory()
    {
        // Arrange
        var strategy = Substitute.For<IResilienceStrategy>();

        var factory = Substitute.For<
            Func<IResilienceStrategy>>();

        factory.Invoke().Returns(strategy);

        var sut = new ResiliencePipelineBuilder()
            .AddStrategy(factory);

        // Act
        var result = sut.Build();

        // Assert
        result.Should().NotBeNull();

        factory.Received(1).Invoke();
    }

    [Fact]
    public void Build_WhenCalledMultipleTimes_ShouldInvokeFactoryForEachPipeline()
    {
        // Arrange
        var factory = Substitute.For<
            Func<IResilienceStrategy>>();

        factory.Invoke()
            .Returns(_ => Substitute.For<IResilienceStrategy>());

        var sut = new ResiliencePipelineBuilder()
            .AddStrategy(factory);

        // Act
        var firstPipeline = sut.Build();

        var secondPipeline = sut.Build();

        // Assert
        firstPipeline.Should()
            .NotBeSameAs(secondPipeline);

        factory.Received(2).Invoke();
    }

    [Fact]
    public async Task Build_WhenMultiplePipelinesCreated_ShouldUseSeparateStrategyInstances()
    {
        // Arrange
        var firstStrategy =
            Substitute.For<IResilienceStrategy>();

        var secondStrategy =
            Substitute.For<IResilienceStrategy>();

        firstStrategy.ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(42));

        secondStrategy.ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(100));

        var factory = Substitute.For<
            Func<IResilienceStrategy>>();

        factory.Invoke()
            .Returns(firstStrategy, secondStrategy);

        var sut = new ResiliencePipelineBuilder()
            .AddStrategy(factory);

        // Act
        var firstPipeline = sut.Build();

        var secondPipeline = sut.Build();

        var firstResult = await firstPipeline.ExecuteAsync(
            _ => Task.FromResult(0));

        var secondResult = await secondPipeline.ExecuteAsync(
            _ => Task.FromResult(0));

        // Assert
        firstResult.Should().Be(42);

        secondResult.Should().Be(100);

        factory.Received(2).Invoke();

        await firstStrategy.Received(1)
            .ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                CancellationToken.None);

        await secondStrategy.Received(1)
            .ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                CancellationToken.None);
    }

    [Fact]
    public async Task Build_WhenBuilderChanges_ShouldNotAffectPreviouslyBuiltPipeline()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var firstPipeline = sut.Build();

        var strategy = Substitute.For<IResilienceStrategy>();

        strategy.ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(100));

        // Act
        sut.AddStrategy(() => strategy);

        var secondPipeline = sut.Build();

        var firstResult = await firstPipeline.ExecuteAsync(
            _ => Task.FromResult(42));

        var secondResult = await secondPipeline.ExecuteAsync(
            _ => Task.FromResult(42));

        // Assert
        firstResult.Should().Be(42);

        secondResult.Should().Be(100);

        await strategy.Received(1)
            .ExecuteAsync<int>(
                Arg.Any<Func<CancellationToken, Task<int>>>(),
                CancellationToken.None);
    }

    [Fact]
    public async Task AddTimeout_ShouldConfigureTimeoutPolicy()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var pipeline = sut
            .AddTimeout(options =>
            {
                options.Timeout =
                    TimeSpan.FromMilliseconds(50);
            })
            .Build();

        // Act
        Func<Task> act = () =>
            pipeline.ExecuteAsync<int>(async token =>
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);

                return 42;
            }).WaitAsync(TestTimeout);

        // Assert
        await act.Should()
            .ThrowAsync<ResilienceTimeoutException>();
    }

    [Fact]
    public async Task AddRetry_ShouldConfigureRetryPolicy()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var pipeline = sut
            .AddRetry(options =>
            {
                options.MaxRetryAttempts = 2;

                options.Delay =
                    TimeSpan.FromMilliseconds(1);

                options.MinDelay =
                    TimeSpan.FromMilliseconds(1);

                options.MaxDelay =
                    TimeSpan.FromMilliseconds(10);

                options.UseExponentialBackoff = false;

                options.Jitter = JitterMode.None;

                options.ShouldHandle =
                    ex => ex is IOException;
            })
            .Build();

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<int>(
                    new IOException()),

                _ => Task.FromException<int>(
                    new IOException()),

                _ => Task.FromResult(42));

        // Act
        var result = await pipeline.ExecuteAsync(action);

        // Assert
        result.Should().Be(42);

        await action.Received(3)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task AddCircuitBreaker_ShouldConfigureCircuitBreakerPolicy()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var pipeline = sut
            .AddCircuitBreaker(options =>
            {
                options.FailureThreshold = 1;

                options.BreakDuration =
                    TimeSpan.FromMinutes(1);

                options.ShouldHandle =
                    ex => ex is IOException;
            })
            .Build();

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        // Act
        var exception = await Record.ExceptionAsync(() =>
            pipeline.ExecuteAsync<int>(
                _ => Task.FromException<int>(
                    new IOException())));

        Func<Task> act = () =>
            pipeline.ExecuteAsync(action);

        // Assert
        exception.Should().BeOfType<IOException>();

        await act.Should()
            .ThrowAsync<BrokenCircuitException>();

        await action.DidNotReceive()
            .Invoke(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Build_WhenAllStrategiesConfigured_ShouldBuildWorkingPipeline()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var pipeline = sut
            .AddCircuitBreaker(options =>
            {
                options.FailureThreshold = 1;

                options.BreakDuration =
                    TimeSpan.FromMinutes(1);

                options.ShouldHandle =
                    ex => ex is ResilienceTimeoutException;
            })
            .AddRetry(options =>
            {
                options.MaxRetryAttempts = 2;

                options.Delay =
                    TimeSpan.FromMilliseconds(1);

                options.MinDelay =
                    TimeSpan.FromMilliseconds(1);

                options.MaxDelay =
                    TimeSpan.FromMilliseconds(10);

                options.UseExponentialBackoff = false;

                options.Jitter = JitterMode.None;

                options.ShouldHandle =
                    ex => ex is ResilienceTimeoutException;
            })
            .AddTimeout(options =>
            {
                options.Timeout =
                    TimeSpan.FromMilliseconds(50);
            })
            .Build();

        var executionCount = 0;

        // Act
        var result = await pipeline.ExecuteAsync(async token =>
        {
            executionCount++;

            if (executionCount == 1)
            {
                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);
            }

            return 42;
        }).WaitAsync(TestTimeout);

        var subsequentResult = await pipeline.ExecuteAsync(
            _ => Task.FromResult(100));

        // Assert
        result.Should().Be(42);

        subsequentResult.Should().Be(100);

        executionCount.Should().Be(2);
    }

    [Fact]
    public async Task Build_WhenCircuitBreakerIsConfigured_ShouldKeepPipelineStatesIndependent()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder()
            .AddCircuitBreaker(options =>
            {
                options.FailureThreshold = 1;

                options.BreakDuration =
                    TimeSpan.FromMinutes(1);

                options.ShouldHandle =
                    ex => ex is IOException;
            });

        var firstPipeline = sut.Build();

        var secondPipeline = sut.Build();

        // Act
        var exception = await Record.ExceptionAsync(() =>
            firstPipeline.ExecuteAsync<int>(
                _ => Task.FromException<int>(
                    new IOException())));

        Func<Task> firstExecution = () =>
            firstPipeline.ExecuteAsync(
                _ => Task.FromResult(42));

        var secondResult = await secondPipeline.ExecuteAsync(
            _ => Task.FromResult(100));

        // Assert
        exception.Should().BeOfType<IOException>();

        await firstExecution.Should()
            .ThrowAsync<BrokenCircuitException>();

        secondResult.Should().Be(100);
    }

    [Fact]
    public void AddMethods_ShouldReturnSameBuilderInstance()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        // Act
        var timeoutResult = sut.AddTimeout(_ => { });

        var retryResult = sut.AddRetry(_ => { });

        var circuitBreakerResult =
            sut.AddCircuitBreaker(_ => { });

        // Assert
        timeoutResult.Should().BeSameAs(sut);

        retryResult.Should().BeSameAs(sut);

        circuitBreakerResult.Should().BeSameAs(sut);
    }

    [Fact]
    public void AddTimeout_WhenConfigureIsProvided_ShouldDeferConfigurationUntilBuild()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var configure = Substitute.For<
            Action<TimeoutOptions>>();

        configure
            .When(x => x.Invoke(Arg.Any<TimeoutOptions>()))
            .Do(call =>
            {
                call.Arg<TimeoutOptions>().Timeout =
                    TimeSpan.FromSeconds(1);
            });

        // Act
        sut.AddTimeout(configure);

        // Assert
        configure.DidNotReceive()
            .Invoke(Arg.Any<TimeoutOptions>());
    }

    [Fact]
    public void Build_WhenCalledMultipleTimes_ShouldConfigureSeparateOptionsInstances()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder();

        var configure = Substitute.For<
            Action<RetryOptions>>();

        configure
            .When(x => x.Invoke(Arg.Any<RetryOptions>()))
            .Do(call =>
            {
                var options = call.Arg<RetryOptions>();

                options.MaxRetryAttempts = 2;

                options.Delay =
                    TimeSpan.FromMilliseconds(1);

                options.MinDelay =
                    TimeSpan.FromMilliseconds(1);

                options.MaxDelay =
                    TimeSpan.FromMilliseconds(10);

                options.Jitter = JitterMode.None;
            });

        sut.AddRetry(configure);

        // Act
        sut.Build();

        sut.Build();

        // Assert
        configure.Received(2)
            .Invoke(Arg.Any<RetryOptions>());

        var calls = configure.ReceivedCalls();

        var optionsInstances = System.Linq.Enumerable
            .Select(calls, call =>
                (RetryOptions)call.GetArguments()[0]!)
            .ToArray();

        optionsInstances.Should().HaveCount(2);

        optionsInstances[0].Should()
            .NotBeSameAs(optionsInstances[1]);
    }

    [Fact]
    public void Build_WhenTimeoutOptionsAreInvalid_ShouldThrowArgumentOutOfRangeException()
    {
        // Arrange
        var sut = new ResiliencePipelineBuilder()
            .AddTimeout(options =>
            {
                options.Timeout = TimeSpan.Zero;
            });

        // Act
        Action act = () => sut.Build();

        // Assert
        act.Should()
            .Throw<ArgumentOutOfRangeException>();
    }
}