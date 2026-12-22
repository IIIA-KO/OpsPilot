using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.ListInvestigations;

public sealed record ListInvestigationsQuery(
    Guid WorkspaceId,
    IReadOnlySet<InvestigationStatus> Statuses,
    string? Search,
    DateTimeOffset? CreatedFrom,
    DateTimeOffset? CreatedTo,
    InvestigationSortField SortBy,
    bool Descending,
    int? Page,
    int? PageSize
);
