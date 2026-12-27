using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations;

public sealed record IntegrationDetails(
    Guid Id,
    string Name,
    IntegrationProviderType ProviderType,
    string BaseUrl,
    int TimeoutSeconds,
    string ServiceLabel,
    IntegrationStatus Status,
    bool AuthenticationConfigured,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset CreatedAt
)
{
    public static IntegrationDetails FromIntegration(Integration integration)
    {
        ArgumentNullException.ThrowIfNull(integration);

        return new IntegrationDetails(
            integration.Id,
            integration.Name,
            integration.ProviderType,
            integration.BaseUrl,
            integration.Settings.TimeoutSeconds,
            integration.Settings.ServiceLabel,
            integration.Status,
            integration.Credentials is not null,
            integration.LastValidatedAt,
            integration.CreatedAt
        );
    }
}
