using OpsPilot.Application.Investigations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Abstractions;

public interface IInvestigationRepository
{
    Task AddAsync(Investigation investigation, CancellationToken cancellationToken);

    Task<Investigation?> GetAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken);

    Task<PagedResult<Investigation>> ListAsync(
        Guid workspaceId,
        InvestigationListFilter filter,
        CancellationToken cancellationToken
    );
}
