using System;

namespace Resilite;


public sealed class ResiliencePipelineBuilder
{
    private readonly List<Func<IResilienceStrategy>>
        _strategyFactories = [];

    public ResiliencePipelineBuilder AddStrategy(
        Func<IResilienceStrategy> strategyFactory)
    {
        ArgumentNullException.ThrowIfNull(strategyFactory);

        _strategyFactories.Add(strategyFactory);

        return this;
    }

    public IResiliencePipeline Build()
    {
        var strategies =
            new IResilienceStrategy[_strategyFactories.Count];

        for (var i = 0; i < _strategyFactories.Count; i++)
        {
            strategies[i] = _strategyFactories[i]()
                ?? throw new InvalidOperationException(
                    "Strategy factory returned null.");
        }

        return new ResiliencePipeline(strategies);
    }
}