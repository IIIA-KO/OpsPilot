using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ListAnalysisResults;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Api.Analysis;

internal sealed record ModelResponse(
    string Provider,
    string Name,
    string PromptVersion,
    Guid? ProviderId,
    string? ProviderName
)
{
    public static ModelResponse From(AnalysisOrigin origin) =>
        new(origin.Provider, origin.Model, origin.PromptVersion, origin.ConnectionId, origin.ConnectionName);
}

// Null for results from before the counts were stored.
internal sealed record EvidenceCoverageResponse(int Included, int Total)
{
    public static EvidenceCoverageResponse? From(int? included, int? total) =>
        included is { } includedCount && total is { } totalCount ? new(includedCount, totalCount) : null;
}

internal sealed record UsageResponse(int? InputTokens, int? OutputTokens, long DurationMs);

internal sealed record AnalysisResponse(
    Guid InvestigationId,
    int Version,
    ModelResponse Model,
    UsageResponse Usage,
    EvidenceCoverageResponse? Evidence,
    DateTimeOffset GeneratedAt,
    AnalysisReport Analysis,
    RcaDraft RcaDraft
)
{
    public static AnalysisResponse From(AnalysisDetails details) =>
        new(
            details.InvestigationId,
            details.Version,
            ModelResponse.From(details.Origin),
            new UsageResponse(details.InputTokens, details.OutputTokens, details.DurationMilliseconds),
            EvidenceCoverageResponse.From(details.IncludedEvidenceCount, details.TotalEvidenceCount),
            details.CreatedAt,
            details.Report,
            details.RcaDraft
        );
}

internal sealed record AnalysisRequestSummaryResponse(
    Guid Id,
    string Purpose,
    ModelResponse Model,
    int EvidenceCount,
    DateTimeOffset CreatedAt
);

internal sealed record AnalysisRequestListResponse(IReadOnlyList<AnalysisRequestSummaryResponse> Items)
{
    public static AnalysisRequestListResponse From(AnalysisRequestList list) =>
        new([
            .. list.Items.Select(x => new AnalysisRequestSummaryResponse(
                x.Id,
                Purpose(x.Purpose),
                ModelResponse.From(x.Origin),
                x.EvidenceCount,
                x.CreatedAt
            )),
        ]);

    public static string Purpose(AnalysisRequestPurpose purpose) =>
        purpose switch
        {
            AnalysisRequestPurpose.Analysis => "analysis",
            AnalysisRequestPurpose.EvidenceRequests => "evidence-requests",
            _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, null),
        };
}

internal sealed record AnalysisRequestResponse(
    Guid Id,
    string Purpose,
    ModelResponse Model,
    IReadOnlyList<Guid> EvidenceIds,
    string Context,
    DateTimeOffset CreatedAt
)
{
    public static AnalysisRequestResponse From(AnalysisRequestDetails details) =>
        new(
            details.Id,
            AnalysisRequestListResponse.Purpose(details.Purpose),
            ModelResponse.From(details.Origin),
            details.EvidenceIds,
            details.Context,
            details.CreatedAt
        );
}

internal sealed record LikelyCauseSummaryResponse(string Title, Rating Confidence);

internal sealed record AnalysisResultSummaryResponse(
    int Version,
    ModelResponse Model,
    LikelyCauseSummaryResponse? LikelyCause,
    Rating OverallConfidence,
    UsageResponse Usage,
    EvidenceCoverageResponse? Evidence,
    DateTimeOffset GeneratedAt
);

internal sealed record AnalysisResultListResponse(int? MainVersion, IReadOnlyList<AnalysisResultSummaryResponse> Items)
{
    public static AnalysisResultListResponse From(AnalysisResultList list) =>
        new(
            list.MainVersion,
            [
                .. list.Items.Select(x => new AnalysisResultSummaryResponse(
                    x.Version,
                    ModelResponse.From(x.Origin),
                    x.RcaDraft.LikelyCause is { } cause ? new LikelyCauseSummaryResponse(cause.Title, cause.Confidence) : null,
                    x.Report.OverallConfidence.Level,
                    new UsageResponse(x.InputTokens, x.OutputTokens, x.DurationMilliseconds),
                    EvidenceCoverageResponse.From(x.IncludedEvidenceCount, x.TotalEvidenceCount),
                    x.CreatedAt
                )),
            ]
        );
}

internal sealed record AnalysisRunFailureResponse(string Code, string? Message);

internal sealed record AnalysisRunResponse(
    Guid Id,
    Guid ProviderId,
    string ProviderName,
    string Status,
    int? ResultVersion,
    AnalysisRunFailureResponse? Failure,
    Guid RequestedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt
)
{
    public static AnalysisRunResponse From(AnalysisRunDetails details) =>
        new(
            details.Id,
            details.ProviderId,
            details.ProviderName,
            details.Status switch
            {
                AnalysisRunStatus.Pending => "pending",
                AnalysisRunStatus.Completed => "completed",
                AnalysisRunStatus.Failed => "failed",
                _ => throw new ArgumentOutOfRangeException(nameof(details), details.Status, null),
            },
            details.ResultVersion,
            details.FailureCode is { } code ? new AnalysisRunFailureResponse(code, details.FailureMessage) : null,
            details.RequestedByUserId,
            details.CreatedAt,
            details.FinishedAt
        );
}

internal sealed record AnalysisRunListResponse(IReadOnlyList<AnalysisRunResponse> Items)
{
    public static AnalysisRunListResponse From(AnalysisRunList list) =>
        new([.. list.Items.Select(AnalysisRunResponse.From)]);
}

internal sealed record AISettingsResponse(bool AnalysisEnabled, Guid? DefaultProviderId, bool EvidenceRequestsEnabled)
{
    public static AISettingsResponse From(AISettings settings) =>
        new(settings.AnalysisEnabled, settings.DefaultProviderId, settings.EvidenceRequestsEnabled);
}
