using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;

namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public sealed class InvestigationSteps : IInvestigationSteps
{
    private readonly EvidenceCollector _collector;

    public InvestigationSteps(EvidenceCollector collector)
    {
        this._collector = collector;
    }

    public Task<Result> CollectEvidenceAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        return this._collector.CollectAsync(investigation, job, cancellationToken);
    }

    public Task<Result> AnalyzeAsync(InvestigationDetails investigation, CancellationToken cancellationToken)
    {
        return Task.FromResult<Result>(new Success());
    }
}
