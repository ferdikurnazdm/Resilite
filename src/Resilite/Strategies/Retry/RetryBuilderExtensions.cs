using System;

namespace Resilite;

public static class RetryBuilderExtensions
{
    public static ResiliencePipelineBuilder AddRetry(
        this ResiliencePipelineBuilder builder,
        Action<RetryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);

        ArgumentNullException.ThrowIfNull(configure);

        return builder.AddStrategy(() =>
        {
            var options = new RetryOptions();

            configure(options);

            return new RetryPolicy(options);
        });
    }
}
