namespace OpsPilot.Application.AIProviders.DeleteAIProvider;

public sealed record DeleteAIProviderCommand(Guid WorkspaceId, Guid ProviderId);
