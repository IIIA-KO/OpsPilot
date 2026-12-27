using System.Text.RegularExpressions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public sealed class ProcessInvestigationHandler
{
    private const string TransientFailureCode = "Jobs.TransientFailure";
    private const string ExecutionTimeoutCode = "Jobs.ExecutionTimeout";

    private readonly IJobQueue _jobQueue;
    private readonly IInvestigationRepository _repository;
    private readonly IInvestigationSteps _steps;
    private readonly WorkspaceAccess _access;
    private readonly IAuditWriter _audit;
    private readonly SensitiveDataRedactor _redactor;
    private readonly JobOptions _options;
    private readonly TimeProvider _timeProvider;

    public ProcessInvestigationHandler(
        IJobQueue jobQueue,
        IInvestigationRepository repository,
        IInvestigationSteps steps,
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
            TimeSpan.FromSeconds(this._options.ExecutionTimeLimitSeconds),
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
                (investigation, now) =>
                {
                    decided = ProcessingDecisions.AccessRevoked(investigation, now);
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

        JobWriteResult write = await this.WriteAsync(job, ProcessingDecisions.Begin, cancellationToken);
        while (write.Disposition == JobDispositionKind.Keep)
        {
            Investigation investigation = await this._repository.GetAsync(job.WorkspaceId, job.InvestigationId, execution)
                ?? throw new InvalidOperationException("The investigation of the job does not exist.");
            var details = InvestigationDetails.FromInvestigation(investigation);
            bool collecting = write.Status == InvestigationStatus.CollectingEvidence;

            Result step = collecting
                ? await this._steps.CollectEvidenceAsync(details, job, execution)
                : await this._steps.AnalyzeAsync(details, execution);
            execution.ThrowIfCancellationRequested();

            if (step is Error error)
            {
                JobError diagnostics = this.Diagnostics(error.Code, error.Description);

                return Outcome(await this.FailAsync(
                    job,
                    new InvestigationFailure(error.Code, diagnostics.Message),
                    diagnostics,
                    cancellationToken
                ));
            }

            write = await this.WriteAsync(
                job,
                collecting ? ProcessingDecisions.EvidenceCollected : ProcessingDecisions.Analyzed,
                cancellationToken
            );
        }

        return Outcome(write);
    }

    private void AuditAccessRevoked(ClaimedJob job)
    {
        this._audit.Add(new AuditEntry(AuditActorType.Worker, "Investigation.Cancelled", AuditOutcome.Success)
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
            (investigation, now) => ProcessingDecisions.TransientFailure(investigation, job, error, delay, now),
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
            (investigation, now) => ProcessingDecisions.Failed(investigation, failure, error, now),
            cancellationToken
        );
    }

    private Task<JobWriteResult> WriteAsync(
        ClaimedJob job,
        Func<Investigation, DateTimeOffset, JobDisposition> decide,
        CancellationToken cancellationToken
    )
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();

        return this._jobQueue.WriteAsync(job, investigation => decide(investigation, now), now, cancellationToken);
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
