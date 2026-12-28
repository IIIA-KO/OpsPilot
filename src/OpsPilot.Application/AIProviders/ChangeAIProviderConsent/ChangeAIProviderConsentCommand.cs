namespace OpsPilot.Application.AIProviders.ChangeAIProviderConsent;

public sealed record ChangeAIProviderConsentCommand(Guid WorkspaceId, Guid ProviderId, bool? Allowed, string? BaseUrl);
