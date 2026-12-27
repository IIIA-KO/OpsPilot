namespace OpsPilot.Application.Integrations.UpdateIntegration;

public sealed record UpdateIntegrationCommand(
    Guid WorkspaceId,
    Guid IntegrationId,
    string? Name,
    ConfigurationInput? Configuration,
    CredentialsInput? Credentials
);
