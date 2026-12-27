using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Abstractions;

public interface IIntegrationRepository
{
    void Add(Integration integration);

    void Remove(Integration integration);

    Task<Integration?> GetAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Integration>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);

    // Includes deleted ones, because an investigation keeps its reference to them.
    Task<IReadOnlyList<Integration>> ListSelectedAsync(
        Guid workspaceId,
        IReadOnlyCollection<Guid> integrationIds,
        CancellationToken cancellationToken
    );

    Task<bool> IsNameTakenAsync(
        Guid workspaceId,
        string name,
        Guid? exceptIntegrationId,
        CancellationToken cancellationToken
    );

    Task<bool> IsUsedAsync(Guid workspaceId, Guid integrationId, CancellationToken cancellationToken);
}
