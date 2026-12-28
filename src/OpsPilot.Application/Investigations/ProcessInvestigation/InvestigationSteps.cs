using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public sealed class InvestigationSteps : IInvestigationSteps
{
    private readonly EvidenceCollector _collector;
    private readonly InvestigationAnalyzer _analyzer;

    public InvestigationSteps(EvidenceCollector collector, InvestigationAnalyzer analyzer)
    {
        this._collector = collector;
        this._analyzer = analyzer;
    }

    public Task<Result> CollectEvidenceAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        return this._collector.CollectAsync(investigation, job, cancellationToken);
    }

    public Task<Result<InvestigationResult>> AnalyzeAsync(
        InvestigationDetails investigation,
        ClaimedJob job,
        CancellationToken cancellationToken
    )
    {
        return this._analyzer.AnalyzeAsync(investigation, job, cancellationToken);
    }
}
