using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Resilite.UnitTest;

public sealed class CircuitBreakerPolicyTests
{
    private static readonly TimeSpan TestTimeout =
        TimeSpan.FromSeconds(5);

    [Fact]
    public async Task ExecuteAsync_WhenOperationSucceeds_ShouldReturnResult()
    {
        // Arrange
        var sut = CreatePolicy();

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(42));

        // Act
        var result = await sut.ExecuteAsync(
            action,
            CancellationToken.None);

        // Assert
        result.Should().Be(42);

        await action.Received(1)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenFailureThresholdIsReached_ShouldOpenCircuit()
    {
        // Arrange
        var sut = CreatePolicy(failureThreshold: 2);

        // Act
        var firstException = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        var secondException = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        Func<Task> act = () => ExecuteSuccessAsync(sut);

        // Assert
        firstException.Should().BeOfType<IOException>();

        secondException.Should().BeOfType<IOException>();

        await act.Should()
            .ThrowAsync<BrokenCircuitException>()
            .WithMessage(
                "Circuit is open. The request was blocked.");
    }

    [Fact]
    public async Task ExecuteAsync_BeforeFailureThreshold_ShouldKeepCircuitClosed()
    {
        // Arrange
        var sut = CreatePolicy(failureThreshold: 3);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        // Act
        var result = await ExecuteSuccessAsync(sut);

        // Assert
        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenSuccessfulRequestOccurs_ShouldResetFailureCount()
    {
        // Arrange
        var sut = CreatePolicy(failureThreshold: 2);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        // Act
        var firstResult = await ExecuteSuccessAsync(sut);

        var exception = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        var secondResult = await ExecuteSuccessAsync(sut);

        // Assert
        firstResult.Should().Be(42);

        exception.Should().BeOfType<IOException>();

        secondResult.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCircuitIsOpen_ShouldNotExecuteAction()
    {
        // Arrange
        var sut = CreatePolicy(failureThreshold: 1);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(
                action,
                CancellationToken.None);

        // Assert
        await act.Should()
            .ThrowAsync<BrokenCircuitException>();

        await action.DidNotReceive()
            .Invoke(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenBreakDurationElapsed_ShouldCloseCircuit()
    {
        // Arrange
        var breakDuration = TimeSpan.FromMilliseconds(50);

        var sut = CreatePolicy(
            failureThreshold: 1,
            breakDuration: breakDuration);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await WaitForBreakDurationAsync(breakDuration);

        // Act
        var result = await ExecuteSuccessAsync(sut);

        // Assert
        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCircuitCloses_ShouldAllowSubsequentRequests()
    {
        // Arrange
        var breakDuration = TimeSpan.FromMilliseconds(50);

        var sut = CreatePolicy(
            failureThreshold: 1,
            breakDuration: breakDuration);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await WaitForBreakDurationAsync(breakDuration);

        // Act
        var firstResult = await ExecuteSuccessAsync(sut);

        var secondResult = await ExecuteSuccessAsync(sut);

        var thirdResult = await ExecuteSuccessAsync(sut);

        // Assert
        firstResult.Should().Be(42);

        secondResult.Should().Be(42);

        thirdResult.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCircuitCloses_ShouldResetFailureCount()
    {
        // Arrange
        var breakDuration = TimeSpan.FromMilliseconds(50);

        var sut = CreatePolicy(
            failureThreshold: 2,
            breakDuration: breakDuration);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await WaitForBreakDurationAsync(breakDuration);

        // Act
        var exception = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        var result = await ExecuteSuccessAsync(sut);

        // Assert
        exception.Should().BeOfType<IOException>();

        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenFailuresReachThresholdAfterRecovery_ShouldReopenCircuit()
    {
        // Arrange
        var breakDuration = TimeSpan.FromMilliseconds(250);

        var sut = CreatePolicy(
            failureThreshold: 2,
            breakDuration: breakDuration);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await WaitForBreakDurationAsync(breakDuration);

        // Act
        var firstException = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        var secondException = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        Func<Task> act = () => ExecuteSuccessAsync(sut);

        // Assert
        firstException.Should().BeOfType<IOException>();

        secondException.Should().BeOfType<IOException>();

        await act.Should()
            .ThrowAsync<BrokenCircuitException>();
    }

    [Fact]
    public async Task ExecuteAsync_WhenBreakDurationElapsed_ShouldAllowConcurrentRequests()
    {
        // Arrange
        const int requestCount = 50;

        var breakDuration = TimeSpan.FromMilliseconds(50);

        var sut = CreatePolicy(
            failureThreshold: 1,
            breakDuration: breakDuration);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await WaitForBreakDurationAsync(breakDuration);

        var release = CreateSignal();

        var executionCount = 0;

        async Task<int> ExecuteActionAsync(
            CancellationToken token)
        {
            Interlocked.Increment(ref executionCount);

            await release.Task.WaitAsync(
                TestTimeout,
                token);

            return 42;
        }

        // Act
        var tasks = Enumerable.Range(0, requestCount)
            .Select(_ => sut.ExecuteAsync(
                ExecuteActionAsync,
                CancellationToken.None))
            .ToArray();

        var startedCount = Volatile.Read(
            ref executionCount);

        release.TrySetResult(true);

        var results = await Task.WhenAll(tasks)
            .WaitAsync(TestTimeout);

        // Assert
        startedCount.Should().Be(requestCount);

        executionCount.Should().Be(requestCount);

        results.Should().HaveCount(requestCount);

        results.Should().OnlyContain(
            result => result == 42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenConcurrentFailuresReachThreshold_ShouldOpenCircuit()
    {
        // Arrange
        const int threshold = 10;

        var sut = CreatePolicy(
            failureThreshold: threshold);

        var release = CreateSignal();

        var executionCount = 0;

        async Task<int> ExecuteActionAsync(
            CancellationToken token)
        {
            Interlocked.Increment(ref executionCount);

            await release.Task.WaitAsync(
                TestTimeout,
                token);

            throw new IOException("Concurrent failure.");
        }

        // Act
        var tasks = Enumerable.Range(0, threshold)
            .Select(_ => Record.ExceptionAsync(() =>
                sut.ExecuteAsync(
                    ExecuteActionAsync,
                    CancellationToken.None)))
            .ToArray();

        release.TrySetResult(true);

        var exceptions = await Task.WhenAll(tasks)
            .WaitAsync(TestTimeout);

        Func<Task> act = () => ExecuteSuccessAsync(sut);

        // Assert
        executionCount.Should().Be(threshold);

        exceptions.Should().HaveCount(threshold);

        exceptions.Should().OnlyContain(
            exception => exception is IOException);

        await act.Should()
            .ThrowAsync<BrokenCircuitException>();
    }

    [Fact]
    public async Task ExecuteAsync_WhenExceptionShouldNotBeHandled_ShouldNotIncrementFailureCount()
    {
        // Arrange
        var sut = CreatePolicy(
            failureThreshold: 1,
            shouldHandle: ex => ex is IOException);

        var expected = new InvalidOperationException(
            "Unhandled failure.");

        // Act
        var exception = await Record.ExceptionAsync(() =>
            sut.ExecuteAsync<int>(
                _ => Task.FromException<int>(expected),
                CancellationToken.None));

        var result = await ExecuteSuccessAsync(sut);

        // Assert
        exception.Should().BeSameAs(expected);

        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenHandledExceptionOccurs_ShouldRethrowOriginalException()
    {
        // Arrange
        var sut = CreatePolicy(failureThreshold: 5);

        var expected = new IOException(
            "Network failure.");

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync<int>(
                _ => Task.FromException<int>(expected),
                CancellationToken.None);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<IOException>();

        assertion.Which.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTokenIsAlreadyCancelled_ShouldNotExecuteAction()
    {
        // Arrange
        var sut = CreatePolicy(
            failureThreshold: 1,
            shouldHandle: _ => true);

        using var cts = new CancellationTokenSource();

        cts.Cancel();

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(action, cts.Token);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();

        await action.DidNotReceive()
            .Invoke(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenOperationIsCancelled_ShouldNotIncrementFailureCount()
    {
        // Arrange
        var sut = CreatePolicy(
            failureThreshold: 1,
            shouldHandle: _ => true);

        using var cts = new CancellationTokenSource();

        var started = CreateSignal();

        var execution = sut.ExecuteAsync<int>(
            async token =>
            {
                started.TrySetResult(true);

                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);

                return 42;
            },
            cts.Token);

        await started.Task.WaitAsync(TestTimeout);

        // Act
        cts.Cancel();

        var exception = await Record.ExceptionAsync(
            () => execution.WaitAsync(TestTimeout));

        var result = await ExecuteSuccessAsync(sut);

        // Assert
        exception.Should()
            .BeAssignableTo<OperationCanceledException>();

        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenActionThrowsOperationCanceledException_ShouldKeepCircuitClosed()
    {
        // Arrange
        var sut = CreatePolicy(
            failureThreshold: 1,
            shouldHandle: _ => true);

        var expected = new OperationCanceledException();

        // Act
        var exception = await Record.ExceptionAsync(() =>
            sut.ExecuteAsync<int>(
                _ => Task.FromException<int>(expected),
                CancellationToken.None));

        var result = await ExecuteSuccessAsync(sut);

        // Assert
        exception.Should().BeSameAs(expected);

        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenPreviousCircuitOperationSucceeds_ShouldNotResetCurrentFailureCount()
    {
        // Arrange
        var breakDuration = TimeSpan.FromMilliseconds(250);

        var sut = CreatePolicy(
            failureThreshold: 2,
            breakDuration: breakDuration);

        var release = CreateSignal();

        var previousExecution = sut.ExecuteAsync(
            async token =>
            {
                await release.Task.WaitAsync(
                    TestTimeout,
                    token);

                return 100;
            },
            CancellationToken.None);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await WaitForBreakDurationAsync(breakDuration);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        // Act
        release.TrySetResult(true);

        var previousResult = await previousExecution
            .WaitAsync(TestTimeout);

        var exception = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        Func<Task> act = () => ExecuteSuccessAsync(sut);

        // Assert
        previousResult.Should().Be(100);

        exception.Should().BeOfType<IOException>();

        await act.Should()
            .ThrowAsync<BrokenCircuitException>();
    }

    [Fact]
    public async Task ExecuteAsync_WhenPreviousCircuitOperationFails_ShouldNotIncrementCurrentFailureCount()
    {
        // Arrange
        var breakDuration = TimeSpan.FromMilliseconds(50);

        var sut = CreatePolicy(
            failureThreshold: 1,
            breakDuration: breakDuration);

        var release = CreateSignal();

        var previousExecution = sut.ExecuteAsync<int>(
            async token =>
            {
                await release.Task.WaitAsync(
                    TestTimeout,
                    token);

                throw new IOException(
                    "Previous circuit failure.");
            },
            CancellationToken.None);

        await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        await WaitForBreakDurationAsync(breakDuration);

        await ExecuteSuccessAsync(sut);

        // Act
        release.TrySetResult(true);

        var exception = await Record.ExceptionAsync(
            () => previousExecution.WaitAsync(TestTimeout));

        var result = await ExecuteSuccessAsync(sut);

        // Assert
        exception.Should().BeOfType<IOException>();

        result.Should().Be(42);
    }

    [Fact]
    public async Task ExecuteAsync_WhenOptionsChangeAfterConstruction_ShouldPreserveOriginalConfiguration()
    {
        // Arrange
        var options = new CircuitBreakerOptions
        {
            FailureThreshold = 1,

            BreakDuration = TimeSpan.FromMinutes(1),

            ShouldHandle = ex => ex is IOException
        };

        var sut = new CircuitBreakerPolicy(options);

        options.FailureThreshold = 100;

        options.BreakDuration =
            TimeSpan.FromMilliseconds(1);

        options.ShouldHandle = _ => false;

        // Act
        var exception = await Record.ExceptionAsync(
            () => ExecuteFailureAsync(sut));

        Func<Task> act = () => ExecuteSuccessAsync(sut);

        // Assert
        exception.Should().BeOfType<IOException>();

        await act.Should()
            .ThrowAsync<BrokenCircuitException>();
    }

    [Fact]
    public async Task ExecuteAsync_WhenActionIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var sut = CreatePolicy();

        Func<CancellationToken, Task<int>> action = null!;

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(
                action,
                CancellationToken.None);

        // Assert
        await act.Should()
            .ThrowAsync<ArgumentNullException>()
            .WithParameterName("action");
    }

    private static CircuitBreakerPolicy CreatePolicy(
        int failureThreshold = 3,
        TimeSpan? breakDuration = null,
        Func<Exception, bool>? shouldHandle = null)
    {
        return new CircuitBreakerPolicy(
            new CircuitBreakerOptions
            {
                FailureThreshold = failureThreshold,

                BreakDuration = breakDuration
                    ?? TimeSpan.FromMinutes(1),

                ShouldHandle = shouldHandle
                    ?? (ex => ex is IOException)
            });
    }

    private static Task<int> ExecuteSuccessAsync(
        CircuitBreakerPolicy sut)
    {
        return sut.ExecuteAsync(
            _ => Task.FromResult(42),
            CancellationToken.None);
    }

    private static Task<int> ExecuteFailureAsync(
        CircuitBreakerPolicy sut)
    {
        return sut.ExecuteAsync<int>(
            _ => Task.FromException<int>(
                new IOException("Simulated failure.")),
            CancellationToken.None);
    }

    private static TaskCompletionSource<bool> CreateSignal()
    {
        return new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static Task WaitForBreakDurationAsync(
        TimeSpan breakDuration)
    {
        return Task.Delay(
            breakDuration + TimeSpan.FromMilliseconds(50));
    }
}