using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis.StartAnalysisRun;

public sealed class StartAnalysisRunHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _investigations;
    private readonly IAIProviderRepository _providers;
    private readonly IWorkspaceAISettings _settings;
    private readonly IEvidenceRepository _evidence;
    private readonly IAnalysisRepository _analyses;
    private readonly IInvestigationJobScheduler _scheduler;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AILimits _limits;
    private readonly TimeProvider _timeProvider;

    public StartAnalysisRunHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IInvestigationRepository investigations,
        IAIProviderRepository providers,
        IWorkspaceAISettings settings,
        IEvidenceRepository evidence,
        IAnalysisRepository analyses,
        IInvestigationJobScheduler scheduler,
        IAuditWriter audit,
        IUnitOfWork unitOfWork,
        AILimits limits,
        TimeProvider timeProvider
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._investigations = investigations;
        this._providers = providers;
        this._settings = settings;
        this._evidence = evidence;
        this._analyses = analyses;
        this._scheduler = scheduler;
        this._audit = audit;
        this._unitOfWork = unitOfWork;
        this._limits = limits;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<AnalysisRunDetails>> HandleAsync(
        StartAnalysisRunCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._authorization.AuthorizeAsync(
            command.WorkspaceId,
            WorkspacePermission.CreateInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        if (command.ProviderId is not { } providerId)
        {
            return AnalysisErrors.ProviderRequired;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            Investigation? investigation = await this._investigations.GetAsync(
                command.WorkspaceId,
                command.InvestigationId,
                cancellationToken
            );
            if (investigation is null)
            {
                return InvestigationErrors.NotFound;
            }

            AIProviderConnection? provider = await this._providers.ReadCurrentAsync(
                command.WorkspaceId,
                providerId,
                cancellationToken
            );
            if (provider is null or { DeletedAt: not null })
            {
                return AIProviderConnectionErrors.NotFound;
            }

            if (await this.CheckAsync(investigation, provider, cancellationToken) is { } refusal)
            {
                return refusal;
            }

            AnalysisRun run = this.Start(investigation, provider);
            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return AnalysisRunDetails.FromRun(run);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }

    private async Task<Error?> CheckAsync(
        Investigation investigation,
        AIProviderConnection provider,
        CancellationToken cancellationToken
    )
    {
        if (investigation.Status != InvestigationStatus.Completed)
        {
            return AnalysisErrors.NotCompleted;
        }

        if (!(await this._settings.GetAsync(investigation.WorkspaceId, cancellationToken)).AnalysisEnabled)
        {
            return AnalysisErrors.Disabled;
        }

        if (!provider.HasConsent)
        {
            return AnalysisErrors.ConsentMissing;
        }

        if (await this._scheduler.HasActiveJobAsync(investigation.WorkspaceId, investigation.Id, cancellationToken))
        {
            return AnalysisErrors.RunInProgress;
        }

        // Failed runs count too, because they can cost as much. The first analysis is the one without a run.
        IReadOnlyList<AnalysisRun> runs =
            await this._analyses.ListRunsAsync(investigation.WorkspaceId, investigation.Id, cancellationToken);
        if (runs.Count + 1 >= this._limits.MaximumAnalysesPerInvestigation)
        {
            return AnalysisErrors.LimitReached(this._limits.MaximumAnalysesPerInvestigation);
        }

        return await this._evidence.HasItemsAsync(investigation.WorkspaceId, investigation.Id, cancellationToken)
            ? null
            : AnalysisErrors.EvidenceRemoved;
    }

    private AnalysisRun Start(Investigation investigation, AIProviderConnection provider)
    {
        Guid userId = this._currentUser.UserId;
        Guid jobId = this._scheduler.Schedule(investigation, userId, JobType.ReanalyzeInvestigation, provider.Id);
        var run = new AnalysisRun(
            investigation.WorkspaceId,
            investigation.Id,
            jobId,
            provider.Id,
            provider.Name,
            userId,
            this._timeProvider.GetUtcNow()
        );
        this._analyses.Add(run);
        this._audit.Add(new AuditEntry(AuditActorType.User, "Investigation.AnalysisRequested", AuditOutcome.Success)
        {
            WorkspaceId = investigation.WorkspaceId,
            ActorUserId = userId,
            ResourceType = "Investigation",
            ResourceId = investigation.Id,
            Metadata = new Dictionary<string, string> { ["providerId"] = provider.Id.ToString() },
        });

        return run;
    }
}
