using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations;

public sealed record InvestigationDetails(
    Guid Id,
    Guid WorkspaceId,
    Guid CreatedByUserId,
    string Title,
    string? Description,
    string? Impact,
    InvestigationStatus Status,
    DateTimeOffset From,
    DateTimeOffset To,
    string? ServiceName,
    IReadOnlyList<Guid> IntegrationIds,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    InvestigationFailure? Failure,
    bool CancellationRequested
)
{
    public static InvestigationDetails FromInvestigation(Investigation investigation)
    {
        ArgumentNullException.ThrowIfNull(investigation);

        return new InvestigationDetails(
            investigation.Id,
            investigation.WorkspaceId,
            investigation.CreatedByUserId,
            investigation.Title,
            investigation.Description,
            investigation.Impact,
            investigation.Status,
            investigation.TimeRange.From,
            investigation.TimeRange.To,
            investigation.ServiceName,
            [.. investigation.Integrations.Select(x => x.IntegrationId).Order()],
            investigation.CreatedAt,
            investigation.StartedAt,
            investigation.CompletedAt,
            investigation.Failure,
            investigation.CancellationRequestedAt is not null
        );
    }
}
