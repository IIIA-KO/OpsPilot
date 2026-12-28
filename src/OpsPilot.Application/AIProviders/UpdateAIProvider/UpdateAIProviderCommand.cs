namespace OpsPilot.Application.AIProviders.UpdateAIProvider;

public sealed record UpdateAIProviderCommand(Guid WorkspaceId, Guid ProviderId, AIProviderInput Input);
