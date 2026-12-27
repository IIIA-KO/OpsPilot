namespace OpsPilot.Application.Integrations.DeleteIntegration;

public sealed record DeleteIntegrationCommand(Guid WorkspaceId, Guid IntegrationId);
