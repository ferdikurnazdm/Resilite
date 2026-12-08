using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace Resilite.UnitTest;

public sealed class FallbackExtensionsTests
{
    private static readonly TimeSpan TestTimeout =
        TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Fallback_WhenTaskSucceeds_ShouldReturnOriginalResult()
    {
        // Arrange
        var task = Task.FromResult(42);

        // Act
        var result = await task.Fallback(100);

        // Assert
        result.Should().Be(42);
    }

    [Fact]
    public async Task Fallback_WhenTaskFails_ShouldReturnFallbackValue()
    {
        // Arrange
        var task = Task.FromException<int>(
            new IOException());

        // Act
        var result = await task.Fallback(100);

        // Assert
        result.Should().Be(100);
    }

    [Fact]
    public async Task Fallback_WhenExceptionShouldBeHandled_ShouldReturnFallbackValue()
    {
        // Arrange
        var task = Task.FromException<int>(
            new IOException());

        // Act
        var result = await task.Fallback(
            100,
            shouldHandle: ex => ex is IOException);

        // Assert
        result.Should().Be(100);
    }

    [Fact]
    public async Task Fallback_WhenExceptionShouldNotBeHandled_ShouldPropagateOriginalException()
    {
        // Arrange
        var expected = new InvalidOperationException(
            "Operation failed.");

        var task = Task.FromException<int>(expected);

        // Act
        Func<Task> act = () => task.Fallback(
            100,
            shouldHandle: ex => ex is IOException);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        assertion.Which.Should().BeSameAs(expected);
    }

    [Fact]
    public async Task Fallback_WhenFallbackValueIsNull_ShouldReturnNull()
    {
        // Arrange
        var task = Task.FromException<string?>(
            new IOException());

        // Act
        var result = await task.Fallback(
            fallbackValue: null);

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task Fallback_WhenFallbackValueIsDefault_ShouldReturnDefaultValue()
    {
        // Arrange
        var task = Task.FromException<int>(
            new IOException());

        // Act
        var result = await task.Fallback(default(int));

        // Assert
        result.Should().Be(0);
    }

    [Fact]
    public async Task Fallback_WhenTaskIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        Task<int> task = null!;

        // Act
        Func<Task> act = () => task.Fallback(100);

        // Assert
        await act.Should()
            .ThrowAsync<ArgumentNullException>()
            .WithParameterName("task");
    }

    [Fact]
    public async Task Fallback_WhenTaskIsCancelled_ShouldPropagateCancellation()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        cts.Cancel();

        var task = Task.FromCanceled<int>(cts.Token);

        // Act
        Func<Task> act = () => task.Fallback(
            100,
            shouldHandle: _ => true);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task FallbackAsync_WhenTaskSucceeds_ShouldNotExecuteFallbackAction()
    {
        // Arrange
        var task = Task.FromResult(42);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        // Act
        var result = await task.FallbackAsync(
            fallbackAction);

        // Assert
        result.Should().Be(42);

        _ = fallbackAction.DidNotReceive()
            .Invoke(
                Arg.Any<Exception>(),
                Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FallbackAsync_WhenTaskFails_ShouldExecuteFallbackAction()
    {
        // Arrange
        var expected = new IOException(
            "Operation failed.");

        var task = Task.FromException<int>(expected);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        fallbackAction.Invoke(
                expected,
                CancellationToken.None)
            .Returns(Task.FromResult(100));

        // Act
        var result = await task.FallbackAsync(
            fallbackAction);

        // Assert
        result.Should().Be(100);

        _ = fallbackAction.Received(1)
            .Invoke(expected, CancellationToken.None);
    }

    [Fact]
    public async Task FallbackAsync_WhenExceptionShouldNotBeHandled_ShouldNotExecuteFallbackAction()
    {
        // Arrange
        var expected = new InvalidOperationException(
            "Operation failed.");

        var task = Task.FromException<int>(expected);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        // Act
        Func<Task> act = () => task.FallbackAsync(
            fallbackAction,
            shouldHandle: ex => ex is IOException);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        assertion.Which.Should().BeSameAs(expected);

        _ = fallbackAction.DidNotReceive()
            .Invoke(
                Arg.Any<Exception>(),
                Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FallbackAsync_WhenExceptionShouldBeHandled_ShouldExecuteFallbackAction()
    {
        // Arrange
        var expected = new IOException();

        var task = Task.FromException<int>(expected);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        fallbackAction.Invoke(
                expected,
                CancellationToken.None)
            .Returns(Task.FromResult(100));

        // Act
        var result = await task.FallbackAsync(
            fallbackAction,
            shouldHandle: ex => ex is IOException);

        // Assert
        result.Should().Be(100);

        _ = fallbackAction.Received(1)
            .Invoke(expected, CancellationToken.None);
    }

    [Fact]
    public async Task FallbackAsync_WhenFallbackActionFails_ShouldPropagateFallbackException()
    {
        // Arrange
        var originalException = new IOException(
            "Original operation failed.");

        var fallbackException = new InvalidOperationException(
            "Fallback operation failed.");

        var task = Task.FromException<int>(
            originalException);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        fallbackAction.Invoke(
                Arg.Any<Exception>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.FromException<int>(
                fallbackException));

        // Act
        Func<Task> act = () => task.FallbackAsync(
            fallbackAction);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<InvalidOperationException>();

        assertion.Which.Should()
            .BeSameAs(fallbackException);

        _ = fallbackAction.Received(1)
            .Invoke(
                originalException,
                CancellationToken.None);
    }

    [Fact]
    public async Task FallbackAsync_WhenTaskSucceeds_ShouldNotEvaluateShouldHandle()
    {
        // Arrange
        var task = Task.FromResult(42);

        var shouldHandle = Substitute.For<
            Func<Exception, bool>>();

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        // Act
        var result = await task.FallbackAsync(
            fallbackAction,
            shouldHandle);

        // Assert
        result.Should().Be(42);

        shouldHandle.DidNotReceive()
            .Invoke(Arg.Any<Exception>());
    }

    [Fact]
    public async Task FallbackAsync_WhenTaskFails_ShouldEvaluateShouldHandleOnce()
    {
        // Arrange
        var expected = new IOException();

        var task = Task.FromException<int>(expected);

        var shouldHandle = Substitute.For<
            Func<Exception, bool>>();

        shouldHandle.Invoke(expected).Returns(true);

        // Act
        var result = await task.FallbackAsync(
            (_, _) => Task.FromResult(100),
            shouldHandle);

        // Assert
        result.Should().Be(100);

        shouldHandle.Received(1)
            .Invoke(expected);
    }

    [Fact]
    public async Task FallbackAsync_WhenShouldHandleThrows_ShouldPropagateOriginalException()
    {
        // Arrange
        var expected = new IOException(
            "Original operation failed.");

        var task = Task.FromException<int>(expected);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        // Act
        Func<Task> act = () => task.FallbackAsync(
            fallbackAction,
            shouldHandle: _ => throw new InvalidOperationException());

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<IOException>();

        assertion.Which.Should().BeSameAs(expected);

        _ = fallbackAction.DidNotReceive()
            .Invoke(
                Arg.Any<Exception>(),
                Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FallbackAsync_WhenTaskIsCancelled_ShouldNotExecuteFallbackAction()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        cts.Cancel();

        var task = Task.FromCanceled<int>(cts.Token);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        // Act
        Func<Task> act = () => task.FallbackAsync(
            fallbackAction,
            shouldHandle: _ => true);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();

        _ = fallbackAction.DidNotReceive()
            .Invoke(
                Arg.Any<Exception>(),
                Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FallbackAsync_WhenTaskThrowsOperationCanceledException_ShouldNotEvaluateShouldHandle()
    {
        // Arrange
        var expected = new OperationCanceledException();

        var task = Task.FromException<int>(expected);

        var shouldHandle = Substitute.For<
            Func<Exception, bool>>();

        // Act
        Func<Task> act = () => task.FallbackAsync(
            (_, _) => Task.FromResult(100),
            shouldHandle);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<OperationCanceledException>();

        assertion.Which.Should().BeSameAs(expected);

        shouldHandle.DidNotReceive()
            .Invoke(Arg.Any<Exception>());
    }

    [Fact]
    public async Task FallbackAsync_WhenCancellationTokenIsAlreadyCancelled_ShouldNotExecuteFallbackAction()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        cts.Cancel();

        var expected = new IOException();

        var task = Task.FromException<int>(expected);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        var shouldHandle = Substitute.For<
            Func<Exception, bool>>();

        shouldHandle.Invoke(Arg.Any<Exception>())
            .Returns(true);

        // Act
        Func<Task> act = () => task.FallbackAsync(
            fallbackAction,
            shouldHandle,
            cts.Token);

        // Assert
        var assertion = await act.Should()
            .ThrowAsync<IOException>();

        assertion.Which.Should().BeSameAs(expected);

        _ = fallbackAction.DidNotReceive()
            .Invoke(
                Arg.Any<Exception>(),
                Arg.Any<CancellationToken>());

        shouldHandle.DidNotReceive()
            .Invoke(Arg.Any<Exception>());
    }

    [Fact]
    public async Task FallbackAsync_WhenCancellationOccursBeforeFallbackAction_ShouldPropagateCancellation()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        var task = Task.FromException<int>(
            new IOException());

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        Func<Exception, bool> shouldHandle = _ =>
        {
            cts.Cancel();

            return true;
        };

        // Act
        Func<Task> act = () => task.FallbackAsync(
            fallbackAction,
            shouldHandle,
            cts.Token);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();

        _ = fallbackAction.DidNotReceive()
            .Invoke(
                Arg.Any<Exception>(),
                Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FallbackAsync_WithCancellationToken_ShouldForwardTokenToFallbackAction()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        var expected = new IOException();

        var task = Task.FromException<int>(expected);

        var fallbackAction = Substitute.For<
            Func<Exception, CancellationToken, Task<int>>>();

        fallbackAction.Invoke(expected, cts.Token)
            .Returns(Task.FromResult(100));

        // Act
        var result = await task.FallbackAsync(
            fallbackAction,
            cancellationToken: cts.Token);

        // Assert
        result.Should().Be(100);

        _ = fallbackAction.Received(1)
            .Invoke(expected, cts.Token);
    }

    [Fact]
    public async Task FallbackAsync_WhenCancelledDuringFallbackAction_ShouldPropagateCancellation()
    {
        // Arrange
        using var cts = new CancellationTokenSource();

        var started = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var task = Task.FromException<int>(
            new IOException());

        var execution = task.FallbackAsync(
            async (_, token) =>
            {
                started.TrySetResult(true);

                await Task.Delay(
                    Timeout.InfiniteTimeSpan,
                    token);

                return 100;
            },
            cancellationToken: cts.Token);

        await started.Task.WaitAsync(TestTimeout);

        // Act
        cts.Cancel();

        Func<Task> act = () =>
            execution.WaitAsync(TestTimeout);

        // Assert
        await act.Should()
            .ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task FallbackAsync_WhenMultipleOperationsExecuteConcurrently_ShouldKeepResultsIndependent()
    {
        // Arrange
        const int operationCount = 50;

        var release = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var tasks = Enumerable.Range(0, operationCount)
            .Select(index =>
                Task.FromException<int>(new IOException())
                    .FallbackAsync(async (_, token) =>
                    {
                        await release.Task.WaitAsync(
                            TestTimeout,
                            token);

                        return index;
                    }))
            .ToArray();

        release.TrySetResult(true);

        var results = await Task.WhenAll(tasks)
            .WaitAsync(TestTimeout);

        // Assert
        results.Should().Equal(
            Enumerable.Range(0, operationCount));
    }

    [Fact]
    public async Task FallbackAsync_WhenTaskIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        Task<int> task = null!;

        // Act
        Func<Task> act = () => task.FallbackAsync(
            (_, _) => Task.FromResult(100));

        // Assert
        await act.Should()
            .ThrowAsync<ArgumentNullException>()
            .WithParameterName("task");
    }

    [Fact]
    public async Task FallbackAsync_WhenFallbackActionIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var task = Task.FromResult(42);

        Func<Exception, CancellationToken, Task<int>>
            fallbackAction = null!;

        // Act
        Func<Task> act = () => task.FallbackAsync(
            fallbackAction);

        // Assert
        await act.Should()
            .ThrowAsync<ArgumentNullException>()
            .WithParameterName("fallbackAction");
    }
}