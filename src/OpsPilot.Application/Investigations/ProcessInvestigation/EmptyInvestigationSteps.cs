using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public sealed class EmptyInvestigationSteps : IInvestigationSteps
{
    public Task<Result> CollectEvidenceAsync(InvestigationDetails investigation, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result>(new Success());
    }

    public Task<Result> AnalyzeAsync(InvestigationDetails investigation, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result>(new Success());
    }
}
