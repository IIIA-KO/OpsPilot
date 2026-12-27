using OpsPilot.Application.Investigations;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

public interface IInvestigationSteps
{
    Task<Result> CollectEvidenceAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    );

    Task<Result> AnalyzeAsync(InvestigationDetails investigation, CancellationToken cancellationToken);
}
