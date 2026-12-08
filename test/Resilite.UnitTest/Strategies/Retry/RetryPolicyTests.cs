using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Resilite.UnitTest;

public sealed class RetryPolicyTests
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
    public async Task ExecuteAsync_WhenHandledExceptionOccurs_ShouldRetryUntilSuccess()
    {
        // Arrange
        var sut = CreatePolicy(maxRetryAttempts: 5);

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<int>(
                    new IOException("Transient failure.")),

                _ => Task.FromException<int>(
                    new IOException("Transient failure.")),

                _ => Task.FromResult(42));

        // Act
        var result = await sut.ExecuteAsync(
            action,
            CancellationToken.None);

        // Assert
        result.Should().Be(42);

        await action.Received(3)
            .Invoke(CancellationToken.None);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public async Task ExecuteAsync_WhenAllAttemptsFail_ShouldExecuteInitialAttemptPlusConfiguredRetries(
        int maxRetryAttempts)
    {
        // Arrange
        var sut = CreatePolicy(
            maxRetryAttempts: maxRetryAttempts);

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<int>(
                new IOException("Persistent failure.")));

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(
                action,
                CancellationToken.None);

        // Assert
        await act.Should()
            .ThrowAsync<IOException>();

        await action.Received(1 + maxRetryAttempts)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenRetryLimitIsExceeded_ShouldRethrowLastException()
    {
        // Arrange
        var sut = CreatePolicy(maxRetryAttempts: 2);

        var firstException =
            new IOException("First failure.");

        var secondException =
            new IOException("Second failure.");

        var lastException =
            new IOException("Last failure.");

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<int>(firstException),

                _ => Task.FromException<int>(secondException),

                _ => Task.FromException<int>(lastException));

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(
                action,
                CancellationToken.None);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<IOException>();

        assertion.Which.Should()
            .BeSameAs(lastException);

        await action.Received(3)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenExceptionShouldNotBeHandled_ShouldNotRetry()
    {
        // Arrange
        var sut = CreatePolicy(
            shouldHandle: ex => ex is IOException);

        var expected = new InvalidOperationException(
            "Non-transient failure.");

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<int>(expected));

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(
                action,
                CancellationToken.None);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        assertion.Which.Should()
            .BeSameAs(expected);

        await action.Received(1)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTokenIsAlreadyCancelled_ShouldNotExecuteAction()
    {
        // Arrange
        var sut = CreatePolicy(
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
    public async Task ExecuteAsync_WhenOperationIsCancelled_ShouldNotRetry()
    {
        // Arrange
        var sut = CreatePolicy(
            maxRetryAttempts: 5,
            shouldHandle: _ => true);

        using var cts = new CancellationTokenSource();

        var started = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                var token = call.Arg<CancellationToken>();

                started.TrySetResult(true);

                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);

                return 42;
            });

        var execution = sut.ExecuteAsync(
            action,
            cts.Token);

        await started.Task.WaitAsync(TestTimeout);

        // Act
        cts.Cancel();

        Func<Task> act = () =>
            execution.WaitAsync(TestTimeout);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();

        await action.Received(1)
            .Invoke(cts.Token);
    }

    [Fact]
    public async Task ExecuteAsync_WhenActionThrowsOperationCanceledException_ShouldNotRetry()
    {
        // Arrange
        var sut = CreatePolicy(
            maxRetryAttempts: 5,
            shouldHandle: _ => true);

        var expected = new OperationCanceledException(
            "Operation cancelled.");

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<int>(expected));

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(
                action,
                CancellationToken.None);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<OperationCanceledException>();

        assertion.Which.Should()
            .BeSameAs(expected);

        await action.Received(1)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCancelledDuringRetryDelay_ShouldStopImmediately()
    {
        // Arrange
        var options = CreateOptions(maxRetryAttempts: 10);

        options.Delay = TimeSpan.FromSeconds(30);

        options.MaxDelay = TimeSpan.FromSeconds(30);

        var sut = new RetryPolicy(options);

        using var cts = new CancellationTokenSource();

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<int>(
                new IOException("Transient failure.")));

        var execution = sut.ExecuteAsync(
            action,
            cts.Token);

        // Act
        cts.Cancel();

        Func<Task> act = () =>
            execution.WaitAsync(TestTimeout);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();

        await action.Received(1)
            .Invoke(cts.Token);
    }

    [Fact]
    public async Task ExecuteAsync_WhenRetryLimitIsReached_ShouldNotEvaluateShouldHandleAgain()
    {
        // Arrange
        var shouldHandle = Substitute.For<
            Func<Exception, bool>>();

        shouldHandle.Invoke(Arg.Any<Exception>())
            .Returns(true);

        var sut = CreatePolicy(
            maxRetryAttempts: 2,
            shouldHandle: shouldHandle);

        var expected = new IOException(
            "Persistent failure.");

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<int>(expected));

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync(
                action,
                CancellationToken.None);

        // Assert
        await act.Should()
            .ThrowAsync<IOException>();

        shouldHandle.Received(2)
            .Invoke(expected);

        await action.Received(3)
            .Invoke(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_WhenOperationIsCancelled_ShouldNotEvaluateShouldHandle()
    {
        // Arrange
        var shouldHandle = Substitute.For<
            Func<Exception, bool>>();

        shouldHandle.Invoke(Arg.Any<Exception>())
            .Returns(true);

        var sut = CreatePolicy(
            shouldHandle: shouldHandle);

        // Act
        Func<Task> act = () =>
            sut.ExecuteAsync<int>(
                _ => Task.FromException<int>(
                    new OperationCanceledException()),
                CancellationToken.None);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();

        shouldHandle.DidNotReceive()
            .Invoke(Arg.Any<Exception>());
    }

    [Fact]
    public async Task ExecuteAsync_WithCancellationToken_ShouldForwardTokenToAction()
    {
        // Arrange
        var sut = CreatePolicy();

        using var cts = new CancellationTokenSource();

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<int>(
                    new IOException()),

                _ => Task.FromResult(42));

        // Act
        var result = await sut.ExecuteAsync(
            action,
            cts.Token);

        // Assert
        result.Should().Be(42);

        await action.Received(2)
            .Invoke(cts.Token);

        await action.Received(2)
            .Invoke(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_WhenMultipleOperationsExecuteConcurrently_ShouldKeepAttemptCountsIndependent()
    {
        // Arrange
        const int operationCount = 50;

        var sut = CreatePolicy(maxRetryAttempts: 3);

        var executionCounts = new int[operationCount];

        var release = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<int> ExecuteActionAsync(
            int index,
            CancellationToken token)
        {
            var attempt = Interlocked.Increment(
                ref executionCounts[index]);

            await release.Task.WaitAsync(
                TestTimeout,
                token);

            if (attempt < 3)
            {
                throw new IOException();
            }

            return index;
        }

        // Act
        var tasks = Enumerable.Range(0, operationCount)
            .Select(index =>
                sut.ExecuteAsync(
                    token => ExecuteActionAsync(index, token),
                    CancellationToken.None))
            .ToArray();

        release.TrySetResult(true);

        var results = await Task.WhenAll(tasks)
            .WaitAsync(TestTimeout);

        // Assert
        results.Should().Equal(
            Enumerable.Range(0, operationCount));

        executionCounts.Should()
            .OnlyContain(count => count == 3);
    }

    [Fact]
    public async Task ExecuteAsync_WhenCalledAgain_ShouldResetAttemptCount()
    {
        // Arrange
        var sut = CreatePolicy(maxRetryAttempts: 1);

        var action = Substitute.For<
            Func<CancellationToken, Task<int>>>();

        action.Invoke(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<int>(
                    new IOException()),

                _ => Task.FromResult(42),

                _ => Task.FromException<int>(
                    new IOException()),

                _ => Task.FromResult(100));

        // Act
        var firstResult = await sut.ExecuteAsync(
            action,
            CancellationToken.None);

        var secondResult = await sut.ExecuteAsync(
            action,
            CancellationToken.None);

        // Assert
        firstResult.Should().Be(42);

        secondResult.Should().Be(100);

        await action.Received(4)
            .Invoke(CancellationToken.None);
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

    [Fact]
    public void Constructor_WhenOptionsIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        RetryOptions options = null!;

        // Act
        Action act = () => new RetryPolicy(options);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("options");
    }

    [Fact]
    public void Constructor_WhenMaxRetryAttemptsIsZero_ShouldNotThrow()
    {
        // Arrange
        var options = CreateOptions(maxRetryAttempts: 0);

        // Act
        Action act = () => new RetryPolicy(options);

        // Assert
        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-10)]
    [InlineData(int.MinValue)]
    public void Constructor_WhenMaxRetryAttemptsIsNegative_ShouldThrowArgumentOutOfRangeException(
        int maxRetryAttempts)
    {
        // Arrange
        var options = CreateOptions(
            maxRetryAttempts: maxRetryAttempts);

        // Act
        Action act = () => new RetryPolicy(options);

        // Assert
        act.Should()
            .Throw<ArgumentOutOfRangeException>()
            .WithParameterName(nameof(RetryOptions.MaxRetryAttempts))
            .Which.ActualValue.Should().Be(maxRetryAttempts);
    }

    private static RetryPolicy CreatePolicy(
        int maxRetryAttempts = 3,
        Func<Exception, bool>? shouldHandle = null)
    {
        return new RetryPolicy(
            CreateOptions(
                maxRetryAttempts,
                shouldHandle));
    }

    private static RetryOptions CreateOptions(
        int maxRetryAttempts = 3,
        Func<Exception, bool>? shouldHandle = null)
    {
        return new RetryOptions
        {
            MaxRetryAttempts = maxRetryAttempts,

            Delay = TimeSpan.FromMilliseconds(1),

            MinDelay = TimeSpan.FromMilliseconds(1),

            MaxDelay = TimeSpan.FromMilliseconds(10),

            UseExponentialBackoff = false,

            Jitter = JitterMode.None,

            ShouldHandle = shouldHandle
                ?? (ex => ex is IOException)
        };
    }
}