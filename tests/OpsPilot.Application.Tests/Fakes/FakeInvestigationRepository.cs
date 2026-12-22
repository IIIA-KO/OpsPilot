using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Tests.Fakes;

internal sealed class FakeInvestigationRepository : IInvestigationRepository
{
    public List<Investigation> Saved { get; } = [];

    public InvestigationListFilter? LastFilter { get; private set; }

    public Task AddAsync(Investigation investigation, CancellationToken cancellationToken)
    {
        this.Saved.Add(investigation);
        return Task.CompletedTask;
    }

    public Task<Investigation?> GetAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken)
    {
        return Task.FromResult(this.Saved.SingleOrDefault(i => i.WorkspaceId == workspaceId && i.Id == investigationId));
    }

    public Task<PagedResult<Investigation>> ListAsync(
        Guid workspaceId,
        InvestigationListFilter filter,
        CancellationToken cancellationToken
    )
    {
        this.LastFilter = filter;
        Investigation[] items = [.. this.Saved.Where(i => i.WorkspaceId == workspaceId)];
        return Task.FromResult(new PagedResult<Investigation>(items, filter.Page, filter.PageSize, items.Length));
    }
}
