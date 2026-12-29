using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis;

// What has to happen before anything is sent to an AI provider: the permission is read, and the content is stored.
public sealed class AnalysisCalls
{
    private readonly IAnalysisRepository _repository;
    private readonly IWorkspaceAISettings _settings;
    private readonly IAIProviderRepository _providers;
    private readonly IJobQueue _jobQueue;
    private readonly TimeProvider _timeProvider;

    public AnalysisCalls(
        IAnalysisRepository repository,
        IWorkspaceAISettings settings,
        IAIProviderRepository providers,
        IJobQueue jobQueue,
        TimeProvider timeProvider
    )
    {
        this._repository = repository;
        this._settings = settings;
        this._providers = providers;
        this._jobQueue = jobQueue;
        this._timeProvider = timeProvider;
    }

    public async Task<bool> MayRequestEvidenceAsync(ClaimedJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        return await this._settings.GetAsync(job.WorkspaceId, cancellationToken)
            is { AnalysisEnabled: true, EvidenceRequestsEnabled: true };
    }

    // The provider of the job and no other: a deleted or refused one never sends the evidence somewhere else.
    public async Task<Result<AIProviderConnection>> ReadAllowedAsync(ClaimedJob job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        AISettings settings = await this._settings.GetAsync(job.WorkspaceId, cancellationToken);
        if (!settings.AnalysisEnabled)
        {
            return AnalysisErrors.NotEnabled;
        }

        if (job.AIProviderId is not { } providerId)
        {
            return AnalysisErrors.NotConfigured;
        }

        return await this._providers.ReadCurrentAsync(job.WorkspaceId, providerId, cancellationToken) switch
        {
            null or { DeletedAt: not null } => AnalysisErrors.ProviderDeleted,
            { HasConsent: false } => AnalysisErrors.NotConsented,
            { } connection => connection,
        };
    }

    // Saved before anything is sent, so that a crash or a failed call cannot hide what left the server.
    public async Task<bool> RecordAsync(
        ClaimedJob job,
        AnalysisRequestPurpose purpose,
        AnalysisOrigin origin,
        string content,
        InvestigationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(context);

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        bool recorded = false;
        JobWriteResult write = await this._jobQueue.WriteAsync(
            job,
            subject =>
            {
                recorded = subject.Run is { } run
                    ? run.Status == AnalysisRunStatus.Pending
                    : subject.Investigation is { Status: InvestigationStatus.Analyzing, CancellationRequestedAt: null };
                if (recorded)
                {
                    this._repository.Add(new AnalysisRequest(
                        job.WorkspaceId,
                        job.InvestigationId,
                        job.Id,
                        purpose,
                        origin,
                        content,
                        context.EvidenceIds,
                        now
                    ));
                }

                return JobDisposition.Keep;
            },
            now,
            cancellationToken
        );

        return write.LeaseHeld && recorded;
    }
}
