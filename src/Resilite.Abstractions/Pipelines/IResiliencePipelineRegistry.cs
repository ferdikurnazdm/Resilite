namespace Resilite;

public interface IResiliencePipelineRegistry
{
    IResiliencePipeline Get(string name);
    void Register(
        ResiliencePipelineRegistration registration);
}