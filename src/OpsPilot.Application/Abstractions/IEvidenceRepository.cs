using OpsPilot.Application.Evidence;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.Abstractions;

public interface IEvidenceRepository
{
    Task<IReadOnlyList<EvidenceCollection>> ListCollectionsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<EvidenceItem>> ListItemsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    );

    // In the order of the events.
    Task<IReadOnlyList<EvidenceSummary>> ListSummariesAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    );

    Task<EvidenceItem?> GetItemAsync(
        Guid workspaceId,
        Guid investigationId,
        Guid evidenceId,
        CancellationToken cancellationToken
    );

    // In the order in which the AI asked.
    Task<IReadOnlyList<EvidenceRequest>> ListRequestsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    );

    void Add(EvidenceRequest request, IEnumerable<EvidenceItem> items);

    Task<bool> HasItemsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken);

    void Add(EvidenceCollection collection, IEnumerable<EvidenceItem> items);

    void Replace(EvidenceCollection collection, IEnumerable<EvidenceItem> items);

    Task<int> RemoveOfFinishedInvestigationsAsync(
        DateTimeOffset cutoff,
        IReadOnlyCollection<Guid> except,
        CancellationToken cancellationToken
    );
}
