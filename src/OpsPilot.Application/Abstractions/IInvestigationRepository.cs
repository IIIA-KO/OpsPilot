using OpsPilot.Application.Investigations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Abstractions;

public interface IInvestigationRepository
{
    void Add(Investigation investigation);

    Task<Investigation?> GetAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken);

    Task<PagedResult<Investigation>> ListAsync(
        Guid workspaceId,
        InvestigationListFilter filter,
        CancellationToken cancellationToken
    );
}
