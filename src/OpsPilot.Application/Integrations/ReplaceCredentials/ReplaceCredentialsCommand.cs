namespace OpsPilot.Application.Integrations.ReplaceCredentials;

public sealed record ReplaceCredentialsCommand(Guid WorkspaceId, Guid IntegrationId, CredentialsInput Credentials);
