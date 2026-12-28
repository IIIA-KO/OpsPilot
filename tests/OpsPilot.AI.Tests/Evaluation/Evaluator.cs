using Microsoft.Extensions.Logging;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.AI.Tests.Evaluation;

// Runs the real context builder and analyzer, with one incident in place of the database.
internal sealed class Evaluator(Incident incident, IAIProvider provider, AIProviderOptions options, ILogger<InvestigationAnalyzer> logger)
    : IEvidenceRepository, IAnalysisRepository, IWorkspaceAISettings, IJobQueue, IAIProvider
{
    private int _calls;

    string IAIProvider.Name => provider.Name;

    string IAIProvider.Model => provider.Model;

    private InvestigationContextBuilder ContextBuilder => new(this, new SensitiveDataRedactor([]), new EvidenceOptions());

    public Task<InvestigationContext> ContextAsync(CancellationToken cancellationToken) =>
        this.ContextBuilder.BuildAsync(incident.Details, int.MaxValue, cancellationToken);

    public async Task<Evaluation> RunAsync(CancellationToken cancellationToken)
    {
        // The only attempt, so that a provider error comes back as a result.
        var job = new ClaimedJob(
            Guid.Empty, JobType.AnalyzeInvestigation, incident.Details.WorkspaceId, incident.Details.Id, Guid.Empty, "lease", 1, 1);
        using var slots = new AnalysisSlots(options, new JobOptions());
        var analyzer = new InvestigationAnalyzer(this.ContextBuilder, this, this, this, options, slots, TimeProvider.System, logger, this);

        Result<InvestigationResult> result = await analyzer.AnalyzeAsync(incident.Details, job, cancellationToken);

        return Evaluation.Of(incident, await this.ContextAsync(cancellationToken), result, this._calls);
    }

    Task<Result<AICompletion>> IAIProvider.CompleteAsync(AIRequest request, CancellationToken cancellationToken)
    {
        this._calls++;

        return provider.CompleteAsync(request, cancellationToken);
    }

    Task<IReadOnlyList<EvidenceItem>> IEvidenceRepository.ListItemsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EvidenceItem>>(incident.Items);

    Task<IReadOnlyList<EvidenceCollection>> IEvidenceRepository.ListCollectionsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult(incident.Collections);

    Task<bool> IWorkspaceAISettings.IsAnalysisEnabledAsync(Guid workspaceId, CancellationToken cancellationToken) => Task.FromResult(true);

    Task<JobWriteResult> IJobQueue.WriteAsync(ClaimedJob job, Func<Investigation, JobDisposition> decide, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var investigation = (Investigation)Investigation.Create(
            job.WorkspaceId, Guid.NewGuid(), incident.Details.Title, null, Incident.Start, Incident.End,
            incident.Details.IntegrationIds, TimeSpan.FromDays(1), now).Value!;
        investigation.StartEvidenceCollection(now);
        investigation.StartAnalysis(now);

        return Task.FromResult(JobWriteResult.Written(decide(investigation).Kind, investigation.Status));
    }

    void IAnalysisRepository.Add(AnalysisRequest request)
    {
    }

    void IAnalysisRepository.Add(InvestigationResult result) => throw new NotSupportedException();

    Task<InvestigationResult?> IAnalysisRepository.GetLatestResultAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<IReadOnlyList<AnalysisRequestSummary>> IAnalysisRepository.ListRequestsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<AnalysisRequest?> IAnalysisRepository.GetRequestAsync(Guid workspaceId, Guid investigationId, Guid requestId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    void IEvidenceRepository.Add(EvidenceCollection collection, IEnumerable<EvidenceItem> items) => throw new NotSupportedException();

    void IEvidenceRepository.Replace(EvidenceCollection collection, IEnumerable<EvidenceItem> items) => throw new NotSupportedException();

    Task<int> IEvidenceRepository.RemoveOfFinishedInvestigationsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<bool> IWorkspaceAISettings.SetAnalysisEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<ClaimedJob?> IJobQueue.ClaimAsync(string workerName, TimeSpan leaseDuration, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<HeartbeatResult> IJobQueue.HeartbeatAsync(ClaimedJob job, TimeSpan leaseDuration, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<bool> IJobQueue.ReleaseAsync(ClaimedJob job, DateTimeOffset now, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<int> IJobQueue.SweepExhaustedAsync(DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

    Task<int> IJobQueue.RemoveFinishedAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => throw new NotSupportedException();
}
