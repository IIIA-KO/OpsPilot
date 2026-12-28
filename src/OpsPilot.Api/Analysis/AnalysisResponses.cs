using OpsPilot.Application.Analysis;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Api.Analysis;

internal sealed record ModelResponse(string Provider, string Name, string PromptVersion)
{
    public static ModelResponse From(AnalysisOrigin origin) => new(origin.Provider, origin.Model, origin.PromptVersion);
}

internal sealed record UsageResponse(int? InputTokens, int? OutputTokens, long DurationMs);

internal sealed record AnalysisResponse(
    Guid InvestigationId,
    int Version,
    ModelResponse Model,
    UsageResponse Usage,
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
            details.CreatedAt,
            details.Report,
            details.RcaDraft
        );
}

internal sealed record AnalysisRequestSummaryResponse(Guid Id, ModelResponse Model, int EvidenceCount, DateTimeOffset CreatedAt);

internal sealed record AnalysisRequestListResponse(IReadOnlyList<AnalysisRequestSummaryResponse> Items)
{
    public static AnalysisRequestListResponse From(AnalysisRequestList list) =>
        new([
            .. list.Items.Select(x => new AnalysisRequestSummaryResponse(
                x.Id,
                ModelResponse.From(x.Origin),
                x.EvidenceCount,
                x.CreatedAt
            )),
        ]);
}

internal sealed record AnalysisRequestResponse(
    Guid Id,
    ModelResponse Model,
    IReadOnlyList<Guid> EvidenceIds,
    string Context,
    DateTimeOffset CreatedAt
)
{
    public static AnalysisRequestResponse From(AnalysisRequestDetails details) =>
        new(details.Id, ModelResponse.From(details.Origin), details.EvidenceIds, details.Context, details.CreatedAt);
}

internal sealed record AISettingsResponse(bool AnalysisEnabled)
{
    public static AISettingsResponse From(AISettings settings) => new(settings.AnalysisEnabled);
}
