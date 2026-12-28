using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Analysis;

public sealed record AnalysisRunDetails(
    Guid Id,
    Guid ProviderId,
    string ProviderName,
    AnalysisRunStatus Status,
    int? ResultVersion,
    string? FailureCode,
    string? FailureMessage,
    Guid RequestedByUserId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt
)
{
    public static AnalysisRunDetails FromRun(AnalysisRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return new AnalysisRunDetails(
            run.Id,
            run.ProviderId,
            run.ProviderName,
            run.Status,
            run.ResultVersion,
            run.FailureCode,
            run.FailureMessage,
            run.RequestedByUserId,
            run.CreatedAt,
            run.FinishedAt
        );
    }
}

public sealed record AnalysisRunList(IReadOnlyList<AnalysisRunDetails> Items);
