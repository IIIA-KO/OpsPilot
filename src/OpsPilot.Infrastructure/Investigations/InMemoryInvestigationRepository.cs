using System.Collections.Concurrent;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Infrastructure.Investigations;

public sealed class InMemoryInvestigationRepository : IInvestigationRepository
{
    private readonly ConcurrentDictionary<(Guid WorkspaceId, Guid Id), Investigation> _investigations = new();

    public Task AddAsync(Investigation investigation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(investigation);

        this._investigations[(investigation.WorkspaceId, investigation.Id)] = investigation;

        return Task.CompletedTask;
    }

    public Task<Investigation?> GetAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken)
    {
        return Task.FromResult(this._investigations.GetValueOrDefault((workspaceId, investigationId)));
    }

    public Task<PagedResult<Investigation>> ListAsync(
        Guid workspaceId,
        InvestigationListFilter filter,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(filter);

        IEnumerable<Investigation> query = this._investigations.Values.Where(i => i.WorkspaceId == workspaceId);

        if (filter.Statuses.Count > 0)
        {
            query = query.Where(i => filter.Statuses.Contains(i.Status));
        }

        if (filter.Search is { } search)
        {
            query = query.Where(i => i.Title.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        if (filter.CreatedFrom is { } createdFrom)
        {
            query = query.Where(i => i.CreatedAt >= createdFrom);
        }

        if (filter.CreatedTo is { } createdTo)
        {
            query = query.Where(i => i.CreatedAt <= createdTo);
        }

        IOrderedEnumerable<Investigation> ordered = (filter.SortBy, filter.Descending) switch
        {
            (InvestigationSortField.Title, false) => query.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            (InvestigationSortField.Title, true) => query.OrderByDescending(i => i.Title, StringComparer.OrdinalIgnoreCase),
            (_, false) => query.OrderBy(i => i.CreatedAt),
            (_, true) => query.OrderByDescending(i => i.CreatedAt),
        };

        Investigation[] matches = [.. ordered.ThenBy(i => i.Id)];
        Investigation[] page = [.. matches.Skip((int)Math.Min((filter.Page - 1L) * filter.PageSize, matches.Length)).Take(filter.PageSize)];

        return Task.FromResult(new PagedResult<Investigation>(page, filter.Page, filter.PageSize, matches.Length));
    }
}
