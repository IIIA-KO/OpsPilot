using System.Text.RegularExpressions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public sealed class ProcessInvestigationHandler
{
    private const string TransientFailureCode = "Jobs.TransientFailure";
    private const string ExecutionTimeoutCode = "Jobs.ExecutionTimeout";

    private readonly IJobQueue _jobQueue;
    private readonly IInvestigationRepository _repository;
    private readonly IInvestigationSteps _steps;
    private readonly IInvestigationJobScheduler _scheduler;
    private readonly IAnalysisRepository _analyses;
    private readonly IWorkspaceAISettings _aiSettings;
    private readonly WorkspaceAccess _access;
    private readonly IAuditWriter _audit;
    private readonly SensitiveDataRedactor _redactor;
    private readonly JobOptions _options;
    private readonly TimeProvider _timeProvider;

    public ProcessInvestigationHandler(
        IJobQueue jobQueue,
        IInvestigationRepository repository,
        IInvestigationSteps steps,
        IInvestigationJobScheduler scheduler,
        IAnalysisRepository analyses,
        IWorkspaceAISettings aiSettings,
        IWorkspaceMembershipReader membershipReader,
        IAuditWriter audit,
        SensitiveDataRedactor redactor,
        JobOptions options,
        TimeProvider timeProvider
    )
    {
        this._jobQueue = jobQueue;
        this._repository = repository;
        this._steps = steps;
        this._scheduler = scheduler;
        this._analyses = analyses;
        this._aiSettings = aiSettings;
        this._access = new WorkspaceAccess(membershipReader);
        this._audit = audit;
        this._redactor = redactor;
        this._options = options;
        this._timeProvider = timeProvider;
    }

    public async Task<ProcessingResult> HandleAsync(
        ClaimedJob job,
        CancellationToken interruption,
        CancellationToken shutdown
    )
    {
        ArgumentNullException.ThrowIfNull(job);

        using var timeLimit = new CancellationTokenSource(
            TimeSpan.FromSeconds(
                job.Type == JobType.RunInvestigation
                    ? this._options.ExecutionTimeLimitSeconds
                    : this._options.AnalysisTimeLimitSeconds
            ),
            this._timeProvider
        );
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(
            shutdown,
            interruption,
            timeLimit.Token
        );

        try
        {
            return await this.RunAsync(job, execution.Token, shutdown);
        }
        catch (Exception exception) when (!shutdown.IsCancellationRequested)
        {
            return await this.RecordFailureAsync(job, exception, timeLimit.IsCancellationRequested, interruption, shutdown);
        }
    }

    private async Task<ProcessingResult> RunAsync(
        ClaimedJob job,
        CancellationToken execution,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._access.AuthorizeAsync(
            job.InitiatedByUserId,
            job.WorkspaceId,
            WorkspacePermission.CreateInvestigations,
            cancellationToken
        );
        if (access is Error)
        {
            JobDisposition? decided = null;
            JobWriteResult revoked = await this.WriteAsync(
                job,
                (subject, now) =>
                {
                    decided = ProcessingDecisions.AccessRevoked(subject, now);
                    // Added here, so the job write saves it, and a lost lease never reaches it.
                    if (decided.Error?.Code == ProcessingDecisions.AccessRevokedCode)
                    {
                        this.AuditAccessRevoked(job);
                    }

                    return decided;
                },
                cancellationToken
            );

            return revoked.LeaseHeld && decided?.Error?.Code == ProcessingDecisions.AccessRevokedCode
                ? new ProcessingResult(ProcessingOutcome.AccessRevoked)
                : Outcome(revoked);
        }

        JobWriteResult begun = await this.WriteAsync(job, ProcessingDecisions.Begin, cancellationToken);
        if (begun.Disposition != JobDispositionKind.Keep)
        {
            return Outcome(begun);
        }

        Investigation investigation = await this._repository.GetAsync(job.WorkspaceId, job.InvestigationId, execution)
            ?? throw new InvalidOperationException("The investigation of the job does not exist.");
        var details = InvestigationDetails.FromInvestigation(investigation);

        return job.Type switch
        {
            JobType.RunInvestigation => await this.CollectAsync(job, details, execution, cancellationToken),
            JobType.AnalyzeInvestigation or JobType.ReanalyzeInvestigation => await this.AnalyzeAsync(job, details, execution, cancellationToken),
            _ => throw new InvalidOperationException($"There is no handler for the job type {job.Type}."),
        };
    }

    private async Task<ProcessingResult> CollectAsync(
        ClaimedJob job,
        InvestigationDetails details,
        CancellationToken execution,
        CancellationToken cancellationToken
    )
    {
        // Jobs from before the analysis had its own job can stop in Analyzing. Their evidence is complete.
        if (details.Status == InvestigationStatus.CollectingEvidence)
        {
            Result collected = await this._steps.CollectEvidenceAsync(details, job, execution);
            execution.ThrowIfCancellationRequested();
            if (collected is Error error)
            {
                return await this.FailAsync(job, error, cancellationToken);
            }
        }

        AISettings settings = await this._aiSettings.GetAsync(job.WorkspaceId, cancellationToken);

        return Outcome(await this.WriteAsync(
            job,
            (subject, now) =>
            {
                JobDisposition disposition = ProcessingDecisions.EvidenceCollected(subject, now);
                // Added here, so that this job ends and the next one starts in the same transaction.
                if (subject.Investigation.Status == InvestigationStatus.Analyzing)
                {
                    this._scheduler.Schedule(
                        subject.Investigation,
                        job.InitiatedByUserId,
                        JobType.AnalyzeInvestigation,
                        settings.DefaultProviderId
                    );
                }

                return disposition;
            },
            cancellationToken
        ));
    }

    private async Task<ProcessingResult> AnalyzeAsync(
        ClaimedJob job,
        InvestigationDetails details,
        CancellationToken execution,
        CancellationToken cancellationToken
    )
    {
        Result<InvestigationResult> analyzed = await this._steps.AnalyzeAsync(details, job, execution);
        execution.ThrowIfCancellationRequested();
        if (analyzed is not InvestigationResult result)
        {
            return await this.FailAsync(
                job,
                analyzed is Error error ? error : InvestigationErrors.ProcessingFailed,
                cancellationToken
            );
        }

        return Outcome(await this.WriteAsync(
            job,
            (subject, now) =>
            {
                bool analyzing = subject.Run is { } run
                    ? run.Status == AnalysisRunStatus.Pending
                    : subject.Investigation.Status == InvestigationStatus.Analyzing;
                JobDisposition disposition = ProcessingDecisions.Analyzed(subject, result.Version, now);
                if (analyzing && disposition.Kind == JobDispositionKind.Complete)
                {
                    this._analyses.Add(result);
                }

                return disposition;
            },
            cancellationToken
        ));
    }

    private async Task<ProcessingResult> FailAsync(ClaimedJob job, Error error, CancellationToken cancellationToken)
    {
        JobError diagnostics = this.Diagnostics(error.Code, error.Description);

        return Outcome(await this.FailAsync(
            job,
            new InvestigationFailure(error.Code, diagnostics.Message),
            diagnostics,
            cancellationToken
        ));
    }

    private void AuditAccessRevoked(ClaimedJob job)
    {
        this._audit.Add(new AuditEntry(
            AuditActorType.Worker,
            job.Type == JobType.ReanalyzeInvestigation ? "Investigation.AnalysisStopped" : "Investigation.Cancelled",
            AuditOutcome.Success
        )
        {
            WorkspaceId = job.WorkspaceId,
            ResourceType = "Investigation",
            ResourceId = job.InvestigationId,
            Metadata = new Dictionary<string, string> { ["reason"] = "AccessRevoked" },
        });
    }

    private async Task<ProcessingResult> RecordFailureAsync(
        ClaimedJob job,
        Exception exception,
        bool timedOut,
        CancellationToken interruption,
        CancellationToken cancellationToken
    )
    {
        bool interrupted = exception is OperationCanceledException && interruption.IsCancellationRequested;
        if (!timedOut && !interrupted && !FailureClassifier.IsTransient(exception))
        {
            JobWriteResult failed = await this.FailAsync(
                job,
                InvestigationFailure.From(InvestigationErrors.ProcessingFailed),
                this.Diagnostics(InvestigationErrors.ProcessingFailed.Code, exception),
                cancellationToken
            );

            return Outcome(failed) with { Exception = exception };
        }

        JobError error = this.Diagnostics(timedOut ? ExecutionTimeoutCode : TransientFailureCode, exception);
        TimeSpan delay = RetryBackoff.Delay(
            job.Attempts,
            this._options,
            (exception as TransientJobException)?.RetryAfter
        );
        JobWriteResult write = await this.WriteAsync(
            job,
            (subject, now) => ProcessingDecisions.TransientFailure(subject, job, error, delay, now),
            cancellationToken
        );

        return Outcome(write) with { Exception = exception };
    }

    private Task<JobWriteResult> FailAsync(
        ClaimedJob job,
        InvestigationFailure failure,
        JobError error,
        CancellationToken cancellationToken
    )
    {
        return this.WriteAsync(
            job,
            (subject, now) => ProcessingDecisions.Failed(subject, failure, error, now),
            cancellationToken
        );
    }

    private Task<JobWriteResult> WriteAsync(
        ClaimedJob job,
        Func<JobSubject, DateTimeOffset, JobDisposition> decide,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();

        return this._jobQueue.WriteAsync(job, subject => decide(subject, now), now, cancellationToken);
    }

    private JobError Diagnostics(string code, Exception exception)
    {
        return this.Diagnostics(code, $"{exception.GetType().Name}: {exception.Message}", exception.GetType().Name);
    }

    private JobError Diagnostics(string code, string message, string? fallback = null)
    {
        string safe;
        try
        {
            safe = this._redactor.Redact(message);
        }
        catch (RegexMatchTimeoutException)
        {
            safe = fallback ?? code;
        }

        return new JobError(
            StorableText.Cut(code, JobError.CodeMaxLength),
            StorableText.Cut(safe, JobError.MessageMaxLength)
        );
    }

    private static ProcessingResult Outcome(JobWriteResult write) =>
        write.Disposition switch
        {
            null => new ProcessingResult(ProcessingOutcome.LeaseLost),
            JobDispositionKind.Complete => new ProcessingResult(ProcessingOutcome.Completed),
            JobDispositionKind.Cancel => new ProcessingResult(ProcessingOutcome.Cancelled),
            JobDispositionKind.Fail => new ProcessingResult(ProcessingOutcome.Failed),
            JobDispositionKind.Retry => new ProcessingResult(ProcessingOutcome.RetryScheduled),
            JobDispositionKind.Keep => throw new InvalidOperationException("The job was left in processing."),
            _ => throw new ArgumentOutOfRangeException(nameof(write), write.Disposition, null),
        };
}
