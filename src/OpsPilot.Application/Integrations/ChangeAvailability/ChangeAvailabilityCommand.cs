namespace OpsPilot.Application.Integrations.ChangeAvailability;

public sealed record ChangeAvailabilityCommand(Guid WorkspaceId, Guid IntegrationId, bool Enabled);
