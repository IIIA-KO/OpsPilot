using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders.CreateAIProvider;

public sealed record CreateAIProviderCommand(Guid WorkspaceId, AIProviderKind? Kind, AIProviderInput Input);
