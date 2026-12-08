using System;

namespace Resilite;

public static class TimeoutBuilderExtensions
{
    public static ResiliencePipelineBuilder AddTimeout(
        this ResiliencePipelineBuilder builder,
        Action<TimeoutOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);

        ArgumentNullException.ThrowIfNull(configure);

        return builder.AddStrategy(() =>
        {
            var options = new TimeoutOptions();

            configure(options);

            return new TimeoutPolicy(options);
        });
    }
}
