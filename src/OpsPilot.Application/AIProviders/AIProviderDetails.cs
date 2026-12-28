using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders;

public sealed record AIProviderDetails(
    Guid Id,
    string Name,
    AIProviderKind Kind,
    string BaseUrl,
    string Model,
    AIProviderLimits Limits,
    bool ApiKeyConfigured,
    DateTimeOffset? ConsentedAt,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset CreatedAt
)
{
    public static AIProviderDetails FromProvider(AIProviderConnection provider)
    {
        ArgumentNullException.ThrowIfNull(provider);

        return new AIProviderDetails(
            provider.Id,
            provider.Name,
            provider.Kind,
            provider.BaseUrl,
            provider.Model,
            provider.Limits,
            provider.ApiKey is not null,
            provider.ConsentedAt,
            provider.LastValidatedAt,
            provider.CreatedAt
        );
    }
}
