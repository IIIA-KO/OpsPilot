using OpsPilot.Application.Investigations;

namespace OpsPilot.Api.Investigations;

internal sealed record TimeRangeResponse(DateTimeOffset From, DateTimeOffset To);

internal sealed record InvestigationResponse(
    Guid Id,
    Guid WorkspaceId,
    string Title,
    string? Description,
    string Status,
    TimeRangeResponse TimeRange,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt
)
{
    public static InvestigationResponse From(InvestigationDetails details) =>
        new(
            details.Id,
            details.WorkspaceId,
            details.Title,
            details.Description,
            InvestigationStatusMapping.ToApi(details.Status),
            new TimeRangeResponse(details.From, details.To),
            details.CreatedAt,
            details.StartedAt,
            details.CompletedAt
        );
}

internal sealed record InvestigationSummaryResponse(
    Guid Id,
    string Title,
    string? Description,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt
)
{
    public static InvestigationSummaryResponse From(InvestigationDetails details) =>
        new(
            details.Id,
            details.Title,
            details.Description,
            InvestigationStatusMapping.ToApi(details.Status),
            details.CreatedAt,
            details.StartedAt,
            details.CompletedAt
        );
}

internal sealed record AcceptedInvestigationResponse(
    Guid Id,
    string Title,
    string Status,
    DateTimeOffset CreatedAt,
    string StatusUrl
);

internal sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
