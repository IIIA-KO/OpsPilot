using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations;

public enum InvestigationSortField
{
    CreatedAt = 0,
    Title = 1,
}

public sealed record InvestigationListFilter(
    IReadOnlySet<InvestigationStatus> Statuses,
    string? Search,
    DateTimeOffset? CreatedFrom,
    DateTimeOffset? CreatedTo,
    InvestigationSortField SortBy,
    bool Descending,
    int Page,
    int PageSize
);
