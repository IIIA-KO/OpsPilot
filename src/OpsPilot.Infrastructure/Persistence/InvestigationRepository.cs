using Microsoft.EntityFrameworkCore;
using OpsPilot.Application;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class InvestigationRepository : IInvestigationRepository
{
    private const string EscapeCharacter = "\\";

    private readonly OpsPilotDbContext _context;

    public InvestigationRepository(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public void Add(Investigation investigation)
    {
        this._context.Investigations.Add(investigation);
    }

    public Task<Investigation?> GetAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken)
    {
        return this._context.Investigations.Include(x => x.Integrations).SingleOrDefaultAsync(
            x => x.WorkspaceId == workspaceId && x.Id == investigationId,
            cancellationToken
        );
    }

    public async Task<PagedResult<Investigation>> ListAsync(
        Guid workspaceId,
        InvestigationListFilter filter,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(filter);

        IQueryable<Investigation> query = this._context.Investigations
            .AsNoTracking()
            .Include(x => x.Integrations)
            .Where(x => x.WorkspaceId == workspaceId);

        if (filter.Statuses.Count > 0)
        {
            List<InvestigationStatus> statuses = [.. filter.Statuses];
            query = query.Where(x => statuses.Contains(x.Status));
        }

        if (filter.Search is { } search)
        {
            string pattern = $"%{Escape(search)}%";
            query = query.Where(x => EF.Functions.ILike(x.Title, pattern, EscapeCharacter));
        }

        if (filter.CreatedFrom is { } createdFrom)
        {
            DateTimeOffset from = createdFrom.ToUniversalTime();
            query = query.Where(x => x.CreatedAt >= from);
        }

        if (filter.CreatedTo is { } createdTo)
        {
            DateTimeOffset to = createdTo.ToUniversalTime();
            query = query.Where(x => x.CreatedAt <= to);
        }

        IOrderedQueryable<Investigation> ordered = (filter.SortBy, filter.Descending) switch
        {
#pragma warning disable CA1304, CA1311 // Translated to SQL lower(); no .NET culture is involved.
            (InvestigationSortField.Title, false) => query.OrderBy(x => x.Title.ToLower()),
            (InvestigationSortField.Title, true) => query.OrderByDescending(x => x.Title.ToLower()),
#pragma warning restore CA1304, CA1311
            (_, false) => query.OrderBy(x => x.CreatedAt),
            (_, true) => query.OrderByDescending(x => x.CreatedAt),
        };

        int totalCount = await query.CountAsync(cancellationToken);
        int skip = (int)Math.Min((filter.Page - 1L) * filter.PageSize, totalCount);
        List<Investigation> items = await ordered
            .ThenBy(x => x.Id)
            .Skip(skip)
            .Take(filter.PageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Investigation>(items, filter.Page, filter.PageSize, totalCount);
    }

    private static string Escape(string value) =>
        value
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter, StringComparison.Ordinal)
            .Replace("%", EscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", EscapeCharacter + "_", StringComparison.Ordinal);
}
