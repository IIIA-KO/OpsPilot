using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.Abstractions;

public interface IAIProviderRepository
{
    void Add(AIProviderConnection provider);

    Task<AIProviderConnection?> GetAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AIProviderConnection>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<bool> IsNameTakenAsync(
        Guid workspaceId,
        string name,
        Guid exceptProviderId,
        CancellationToken cancellationToken
    );

    // Always reads the database, and includes deleted ones: consent can change while an analysis runs.
    Task<AIProviderConnection?> ReadCurrentAsync(
        Guid workspaceId,
        Guid providerId,
        CancellationToken cancellationToken
    );
}
