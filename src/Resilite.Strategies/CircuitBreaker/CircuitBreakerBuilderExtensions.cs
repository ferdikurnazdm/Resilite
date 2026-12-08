using System;

namespace Resilite;

public static class CircuitBreakerBuilderExtensions
{
    public static ResiliencePipelineBuilder AddCircuitBreaker(
        this ResiliencePipelineBuilder builder,
        Action<CircuitBreakerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);

        ArgumentNullException.ThrowIfNull(configure);

        return builder.AddStrategy(() =>
        {
            var options = new CircuitBreakerOptions();

            configure(options);

            return new CircuitBreakerPolicy(options);
        });
    }
}