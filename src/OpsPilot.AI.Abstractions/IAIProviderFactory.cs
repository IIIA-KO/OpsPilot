namespace OpsPilot.AI.Abstractions;

public interface IAIProviderFactory
{
    IAIProvider Create(AIProviderSettings settings);
}
