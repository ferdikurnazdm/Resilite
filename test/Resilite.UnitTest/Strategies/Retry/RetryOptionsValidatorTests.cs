using System;
using FluentAssertions;
using Xunit;

namespace Resilite.UnitTest;

public sealed class RetryOptionsValidatorTests
{
    [Fact]
    public void Validate_WhenOptionsIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        RetryOptions options = null!;

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("options");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-10)]
    [InlineData(int.MinValue)]
    public void Validate_WhenMaxRetryAttemptsIsNegative_ShouldThrowArgumentOutOfRangeException(
        int maxRetryAttempts)
    {
        // Arrange
        var options = new RetryOptions
        {
            MaxRetryAttempts = maxRetryAttempts
        };

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        var assertion = act.Should()
            .Throw<ArgumentOutOfRangeException>()
            .WithParameterName(nameof(RetryOptions.MaxRetryAttempts));

        assertion.Which.ActualValue.Should()
            .Be(maxRetryAttempts);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(10)]
    public void Validate_WhenMaxRetryAttemptsIsNonNegative_ShouldNotThrow(
        int maxRetryAttempts)
    {
        // Arrange
        var options = new RetryOptions
        {
            MaxRetryAttempts = maxRetryAttempts
        };

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-100)]
    public void Validate_WhenDelayIsNotPositive_ShouldThrowArgumentOutOfRangeException(
        int milliseconds)
    {
        // Arrange
        var delay = TimeSpan.FromMilliseconds(milliseconds);

        var options = new RetryOptions
        {
            Delay = delay
        };

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        var assertion = act.Should()
            .Throw<ArgumentOutOfRangeException>()
            .WithParameterName(nameof(RetryOptions.Delay));

        assertion.Which.ActualValue.Should()
            .Be(delay);
    }

    [Fact]
    public void Validate_WhenMaxDelayIsLessThanDelay_ShouldThrowArgumentOutOfRangeException()
    {
        // Arrange
        var options = new RetryOptions
        {
            Delay = TimeSpan.FromSeconds(5),

            MaxDelay = TimeSpan.FromSeconds(4)
        };

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        var assertion = act.Should()
            .Throw<ArgumentOutOfRangeException>()
            .WithParameterName(nameof(RetryOptions.MaxDelay));

        assertion.Which.ActualValue.Should()
            .Be(options.MaxDelay);
    }

    [Fact]
    public void Validate_WhenMaxDelayEqualsDelay_ShouldNotThrow()
    {
        // Arrange
        var options = new RetryOptions
        {
            Delay = TimeSpan.FromSeconds(5),

            MaxDelay = TimeSpan.FromSeconds(5)
        };

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_WhenShouldHandleIsNull_ShouldThrowArgumentNullException()
    {
        // Arrange
        var options = new RetryOptions
        {
            ShouldHandle = null!
        };

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        act.Should()
            .Throw<ArgumentNullException>()
            .WithParameterName("options.ShouldHandle");
    }

    [Fact]
    public void Validate_WhenOptionsAreValid_ShouldNotThrow()
    {
        // Arrange
        var options = new RetryOptions
        {
            MaxRetryAttempts = 3,

            Delay = TimeSpan.FromMilliseconds(100),

            MinDelay = TimeSpan.FromMilliseconds(20),

            MaxDelay = TimeSpan.FromSeconds(5),

            UseExponentialBackoff = false,

            Jitter = JitterMode.None,

            ShouldHandle = _ => true
        };

        // Act
        Action act = () =>
            RetryOptionsValidator.Validate(options);

        // Assert
        act.Should().NotThrow();
    }
}