using OpsPilot.Domain;

namespace OpsPilot.Application.AIProviders.TestAIProvider;

public sealed record TestAIProviderCommand(Guid WorkspaceId, Guid ProviderId);

public sealed record AIProviderTest(DateTimeOffset TestedAt, TimeSpan Duration, Error? Failure);
