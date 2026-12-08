using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Resilite;

public static class ServiceCollectionExtensions
{
    private const string DefaultPipelineName = "Default";

    public static IServiceCollection AddResiliteRegistry(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<
            IResiliencePipelineRegistry,
            ResiliencePipelineRegistry>();

        return services;
    }

    public static IServiceCollection AddResilitePipeline(
        this IServiceCollection services,
        string name,
        Action<ResiliencePipelineBuilder> configureBuilder)
    {
        ArgumentNullException.ThrowIfNull(services);

        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        ArgumentNullException.ThrowIfNull(configureBuilder);

        var builder = new ResiliencePipelineBuilder();

        configureBuilder(builder);

        var pipeline = builder.Build();

        services.AddResiliteRegistry();

        services.AddSingleton(
            new ResiliencePipelineRegistration(
                name,
                pipeline));

        return services;
    }

    public static IServiceCollection AddResilitePipeline(
        this IServiceCollection services,
        Action<ResiliencePipelineBuilder> configureBuilder)
    {
        return services.AddResilitePipeline(
            DefaultPipelineName,
            configureBuilder);
    }
}
