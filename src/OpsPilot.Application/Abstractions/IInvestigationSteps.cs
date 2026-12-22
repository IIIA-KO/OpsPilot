using OpsPilot.Application.Investigations;
using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

public interface IInvestigationSteps
{
    Task<Result> CollectEvidenceAsync(InvestigationDetails investigation, CancellationToken cancellationToken);

    Task<Result> AnalyzeAsync(InvestigationDetails investigation, CancellationToken cancellationToken);
}
