using OpsPilot.AI.Abstractions;
using OpsPilot.AI.Anthropic;
using OpsPilot.AI.OpenAICompatible;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Infrastructure;

namespace OpsPilot.Hosting.AI;

internal static class AIProviderExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public void AddAIProviders() => builder.Services.AddAIAccess(Create);
    }

    private static IAIProvider Create(IAIHttpClient client, AIProviderSettings settings) =>
        settings.Kind switch
        {
            AIProviderKind.OpenAICompatible => new OpenAICompatibleProvider(client, settings),
            AIProviderKind.Anthropic => new AnthropicProvider(client, settings),
            _ => throw new ArgumentOutOfRangeException(nameof(settings), settings.Kind, null),
        };
}
