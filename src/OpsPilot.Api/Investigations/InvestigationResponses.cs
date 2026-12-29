using OpsPilot.Application.Investigations;

namespace OpsPilot.Api.Investigations;

internal sealed record TimeRangeResponse(DateTimeOffset From, DateTimeOffset To);

internal sealed record InvestigationContextResponse(string ServiceName);

internal sealed record InvestigationResponse(
    Guid Id,
    Guid WorkspaceId,
    Guid CreatedByUserId,
    string Title,
    string? Description,
    string? Impact,
    string Status,
    TimeRangeResponse TimeRange,
    InvestigationContextResponse? Context,
    IReadOnlyList<Guid> IntegrationIds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    InvestigationFailureResponse? Failure,
    bool CancellationRequested
)
{
    public static InvestigationResponse From(InvestigationDetails details) =>
        new(
            details.Id,
            details.WorkspaceId,
            details.CreatedByUserId,
            details.Title,
            details.Description,
            details.Impact,
            InvestigationStatusMapping.ToApi(details.Status),
            new TimeRangeResponse(details.From, details.To),
            details.ServiceName is { } serviceName ? new InvestigationContextResponse(serviceName) : null,
            details.IntegrationIds,
            details.CreatedAt,
            details.StartedAt,
            details.CompletedAt,
            details.Failure is { } failure ? new InvestigationFailureResponse(failure.Code, failure.Message) : null,
            details.CancellationRequested
        );
}

internal sealed record InvestigationFailureResponse(string Code, string Message);

internal sealed record InvestigationSummaryResponse(
    Guid Id,
    string Title,
    string? Description,
    string Status,
    TimeRangeResponse TimeRange,
    InvestigationContextResponse? Context,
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
            new TimeRangeResponse(details.From, details.To),
            details.ServiceName is { } serviceName ? new InvestigationContextResponse(serviceName) : null,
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
)
{
    public static IResult Accepted(InvestigationDetails details)
    {
        string statusUrl = $"/api/v1/workspaces/{details.WorkspaceId}/investigations/{details.Id}";

        return Results.Accepted(
            statusUrl,
            new AcceptedInvestigationResponse(
                details.Id,
                details.Title,
                InvestigationStatusMapping.ToApi(details.Status),
                details.CreatedAt,
                statusUrl
            )
        );
    }
}

internal sealed record CancelledInvestigationResponse(Guid Id, string Status, bool CancellationRequested);
