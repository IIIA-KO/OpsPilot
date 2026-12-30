using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.AI.Tests.Evaluation;

// Runs the real context builder and analyzer, with one incident in place of the database.
internal sealed class Evaluator(Incident incident, IAIProvider provider, ILogger<InvestigationAnalyzer> logger)
    : IEvidenceRepository, IAnalysisRepository, IWorkspaceAISettings, IJobQueue, IAIProvider,
        IAIProviderRepository, IApiKeyProtector, IAIEndpointPolicy, IAIProviderFactory
{
    private readonly List<EvidenceItem> _requestedItems = [];
    private readonly List<AnalysisRequestSummary> _sent = [];
    private int _calls;

    public List<EvidenceRequest> Requested { get; } = [];

    string IAIProvider.Name => provider.Name;

    string IAIProvider.Model => provider.Model;

    private InvestigationContextBuilder ContextBuilder => new(this, new SensitiveDataRedactor([]), new EvidenceOptions());

    public Task<InvestigationContext> ContextAsync(CancellationToken cancellationToken) =>
        this.ContextBuilder.BuildAsync(incident.Details, int.MaxValue, cancellationToken);

    public async Task<Evaluation> RunAsync(CancellationToken cancellationToken)
    {
        // The only attempt, so that a provider error comes back as a result.
        var job = new ClaimedJob(
            Guid.Empty, JobType.AnalyzeInvestigation, incident.Details.WorkspaceId, incident.Details.Id, Guid.Empty, "lease", 1, 1, Guid.Empty);
        var limits = new AILimits();
        using var slots = new AnalysisSlots(limits);
        var sources = new IncidentSources(incident);
        var redactor = new SensitiveDataRedactor([]);
        var connector = new AIProviderConnector(this, this, this);
        var calls = new AnalysisCalls(this, this, this, this, TimeProvider.System);
        var collector = new EvidenceCollector(
            sources, this, this, new IntegrationConnector(sources), new IntegrationProviderRegistry([sources]), redactor,
            new EvidenceOptions(), new IntegrationLimits(), new JobOptions(), TimeProvider.System, NullLogger<EvidenceCollector>.Instance);
        var requester = new EvidenceRequester(
            this.ContextBuilder, calls, this, this, collector, connector, this, redactor, new EvidenceRequestOptions(),
            new IntegrationLimits(), TimeProvider.System, NullLogger<EvidenceRequester>.Instance);
        var analyzer = new InvestigationAnalyzer(
            this.ContextBuilder, this, calls, requester, connector, limits, new JobOptions(), redactor, slots, TimeProvider.System, logger);

        Result<InvestigationResult> result = await analyzer.AnalyzeAsync(incident.Details, job, cancellationToken);

        return Evaluation.Of(incident, await this.ContextAsync(cancellationToken), result, this._calls);
    }

    Task<Result<AICompletion>> IAIProvider.CompleteAsync(AIRequest request, CancellationToken cancellationToken)
    {
        this._calls++;

        return provider.CompleteAsync(request, cancellationToken);
    }

    Task<IReadOnlyList<EvidenceItem>> IEvidenceRepository.ListItemsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EvidenceItem>>([.. incident.Items, .. this._requestedItems]);

    Task<IReadOnlyList<EvidenceRequest>> IEvidenceRepository.ListRequestsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<EvidenceRequest>>([.. this.Requested]);

    void IEvidenceRepository.Add(EvidenceRequest request, IEnumerable<EvidenceItem> items)
    {
        this.Requested.Add(request);
        this._requestedItems.AddRange(items);
    }

    Task<IReadOnlyList<EvidenceCollection>> IEvidenceRepository.ListCollectionsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult(incident.Collections);

    Task<AISettings> IWorkspaceAISettings.GetAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        Task.FromResult(new AISettings(true, Guid.Empty, incident.Hidden.Count > 0));

    // The limits of a real workspace that keeps the defaults. The provider itself comes from the test.
    Task<AIProviderConnection?> IAIProviderRepository.ReadCurrentAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken)
    {
        var connection = (AIProviderConnection)AIProviderConnection.Create(
            workspaceId,
            "Evaluation",
            AIProviderKind.OpenAICompatible,
            (HttpEndpoint)HttpEndpoint.Create("https://ai.example.com", AIProviderConnectionErrors.InvalidBaseUrl).Value!,
            provider.Model,
            AIProviderLimits.Of(240, 32_000, 16_000),
            Incident.End).Value!;
        connection.GrantConsent(Guid.NewGuid(), Incident.End);

        return Task.FromResult<AIProviderConnection?>(connection);
    }

    bool IAIEndpointPolicy.AllowsConfiguration(HttpEndpoint endpoint) => true;

    IAIProvider IAIProviderFactory.Create(AIProviderSettings settings) => this;

    Task<JobWriteResult> IJobQueue.WriteAsync(ClaimedJob job, Func<JobSubject, JobDisposition> decide, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var investigation = (Investigation)Investigation.Create(
            job.WorkspaceId, Guid.NewGuid(), incident.Details.Title, null, Incident.Start, Incident.End,
            incident.Details.IntegrationIds, TimeSpan.FromDays(1), now).Value!;
        investigation.StartEvidenceCollection(now);
        investigation.StartAnalysis(now);

        return Task.FromResult(JobWriteResult.Written(decide(new JobSubject(investigation)).Kind, investigation.Status));
    }

    void IAnalysisRepository.Add(AnalysisRequest request) =>
        this._sent.Add(new(request.Id, request.Purpose, request.Origin, request.EvidenceIds.Count, request.CreatedAt));

    void IAnalysisRepository.Add(InvestigationResult result) => throw new NotSupportedException();

    Task<IReadOnlyList<InvestigationResult>> IAnalysisRepository.ListResultsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvestigationResult>>([]);

    void IAnalysisRepository.Add(AnalysisRun run) => throw new NotSupportedException();

    Task<InvestigationResult?> IAnalysisRepository.GetResultAsync(Guid workspaceId, Guid investigationId, int? version, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<IReadOnlyList<AnalysisRun>> IAnalysisRepository.ListRunsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    void IAIProviderRepository.Add(AIProviderConnection connection) => throw new NotSupportedException();

    Task<AIProviderConnection?> IAIProviderRepository.GetAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<IReadOnlyList<AIProviderConnection>> IAIProviderRepository.ListAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<bool> IAIProviderRepository.IsNameTakenAsync(Guid workspaceId, string name, Guid exceptProviderId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Result<ProtectedCredentials> IApiKeyProtector.Protect(CredentialOwner owner, string apiKey) => throw new NotSupportedException();

    Result<string> IApiKeyProtector.Unprotect(CredentialOwner owner, ProtectedCredentials apiKey) => throw new NotSupportedException();

    Task<bool> IWorkspaceAISettings.SetDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task IWorkspaceAISettings.ClearDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<IReadOnlyList<EvidenceSummary>> IEvidenceRepository.ListSummariesAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<EvidenceItem?> IEvidenceRepository.GetItemAsync(Guid workspaceId, Guid investigationId, Guid evidenceId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<bool> IEvidenceRepository.HasItemsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<IReadOnlyList<AnalysisRequestSummary>> IAnalysisRepository.ListRequestsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<AnalysisRequestSummary>>([.. this._sent]);

    Task<AnalysisRequest?> IAnalysisRepository.GetRequestAsync(Guid workspaceId, Guid investigationId, Guid requestId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    void IEvidenceRepository.Add(EvidenceCollection collection, IEnumerable<EvidenceItem> items) => throw new NotSupportedException();

    void IEvidenceRepository.Replace(EvidenceCollection collection, IEnumerable<EvidenceItem> items) => throw new NotSupportedException();

    Task<int> IEvidenceRepository.RemoveOfFinishedInvestigationsAsync(
        DateTimeOffset cutoff,
        IReadOnlyCollection<Guid> except,
        CancellationToken cancellationToken
    ) =>
        throw new NotSupportedException();

    Task<bool> IWorkspaceAISettings.SetEvidenceRequestsEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken) =>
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
