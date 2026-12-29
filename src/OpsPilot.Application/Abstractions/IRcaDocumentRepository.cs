using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.Abstractions;

public interface IRcaDocumentRepository
{
    void Add(RcaDocument document);

    Task<RcaDocument?> GetAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> GetUserNamesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken
    );
}
