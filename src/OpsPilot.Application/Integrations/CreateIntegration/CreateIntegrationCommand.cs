using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations.CreateIntegration;

public sealed record CreateIntegrationCommand(
    Guid WorkspaceId,
    string? Name,
    IntegrationProviderType? ProviderType,
    ConfigurationInput? Configuration,
    CredentialsInput? Credentials
);
