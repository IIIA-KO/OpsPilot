using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Analysis;

public sealed record AnalysisDetails(
    Guid InvestigationId,
    int Version,
    AnalysisOrigin Origin,
    AnalysisReport Report,
    RcaDraft RcaDraft,
    int? InputTokens,
    int? OutputTokens,
    long DurationMilliseconds,
    int? IncludedEvidenceCount,
    int? TotalEvidenceCount,
    DateTimeOffset CreatedAt
)
{
    public static AnalysisDetails FromResult(InvestigationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        AnalysisReport report = AnalysisReportReader.Restore(result.Content);

        return new AnalysisDetails(
            result.InvestigationId,
            result.Version,
            result.Origin,
            report,
            RcaDraft.From(report),
            result.InputTokens,
            result.OutputTokens,
            result.DurationMilliseconds,
            result.IncludedEvidenceCount,
            result.TotalEvidenceCount,
            result.CreatedAt
        );
    }
}
