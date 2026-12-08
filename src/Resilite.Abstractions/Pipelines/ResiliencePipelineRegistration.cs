namespace Resilite;

public sealed record ResiliencePipelineRegistration(
    string Name,
    IResiliencePipeline Pipeline);