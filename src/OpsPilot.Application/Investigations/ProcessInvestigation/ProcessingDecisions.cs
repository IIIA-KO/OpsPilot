using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public static class ProcessingDecisions
{
    public const string AccessRevokedCode = "Jobs.AccessRevoked";
    public const string LeaseExpiredCode = "Jobs.LeaseExpired";

    private const string AccessRevokedMessage = "The user who started the job can no longer run investigations here.";

    public static JobDisposition Begin(JobSubject subject, DateTimeOffset now)
    {
        return Guard(
            subject,
            now,
            investigation =>
            {
                if (investigation.Status == InvestigationStatus.Queued)
                {
                    Ensure(investigation.StartEvidenceCollection(now));
                }

                return JobDisposition.Keep;
            },
            _ => JobDisposition.Keep
        );
    }

    public static JobDisposition EvidenceCollected(JobSubject subject, DateTimeOffset now)
    {
        return Guard(
            subject,
            now,
            investigation =>
            {
                if (investigation.Status == InvestigationStatus.CollectingEvidence)
                {
                    Ensure(investigation.StartAnalysis(now));
                }

                return JobDisposition.Complete;
            },
            _ => throw new InvalidOperationException("An analysis run collects no evidence.")
        );
    }

    public static JobDisposition Analyzed(JobSubject subject, int resultVersion, DateTimeOffset now)
    {
        return Guard(
            subject,
            now,
            investigation =>
            {
                Ensure(investigation.Complete(now));
                return JobDisposition.Complete;
            },
            run =>
            {
                Ensure(run.Complete(resultVersion, now));
                return JobDisposition.Complete;
            }
        );
    }

    public static JobDisposition AccessRevoked(JobSubject subject, DateTimeOffset now)
    {
        var error = new JobError(AccessRevokedCode, AccessRevokedMessage);

        return Guard(
            subject,
            now,
            investigation =>
            {
                Ensure(investigation.Cancel(now));
                return JobDisposition.CancelBecause(error);
            },
            run =>
            {
                Ensure(run.Fail(error.Code, error.Message, now));
                return JobDisposition.CancelBecause(error);
            }
        );
    }

    public static JobDisposition Failed(
        JobSubject subject,
        InvestigationFailure failure,
        JobError error,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(failure);

        return Guard(
            subject,
            now,
            investigation =>
            {
                Ensure(investigation.Fail(failure, now));
                return JobDisposition.Fail(error);
            },
            run =>
            {
                Ensure(run.Fail(failure.Code, failure.Message, now));
                return JobDisposition.Fail(error);
            }
        );
    }

    public static JobDisposition TransientFailure(
        JobSubject subject,
        ClaimedJob job,
        JobError error,
        TimeSpan delay,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Attempts >= job.MaxAttempts)
        {
            return Failed(subject, InvestigationFailure.From(InvestigationErrors.ProcessingFailed), error, now);
        }

        var retry = JobDisposition.Retry(error, now + delay);

        return Guard(subject, now, _ => retry, _ => retry);
    }

    public static JobDisposition Exhausted(JobSubject subject, DateTimeOffset now)
    {
        return Failed(
            subject,
            InvestigationFailure.From(InvestigationErrors.ProcessingInterrupted),
            new JobError(LeaseExpiredCode, "The job lease expired after the last attempt."),
            now
        );
    }

    private static JobDisposition Guard(
        JobSubject subject,
        DateTimeOffset now,
        Func<Investigation, JobDisposition> proceed,
        Func<AnalysisRun, JobDisposition> proceedWithRun
    )
    {
        ArgumentNullException.ThrowIfNull(subject);

        return subject.Run is { } run ? Guard(run, proceedWithRun) : Guard(subject.Investigation, now, proceed);
    }

    private static JobDisposition Guard(AnalysisRun run, Func<AnalysisRun, JobDisposition> proceed) =>
        run.Status switch
        {
            AnalysisRunStatus.Completed => JobDisposition.Complete,
            AnalysisRunStatus.Failed => JobDisposition.Fail(
                new JobError(run.FailureCode ?? InvestigationErrors.ProcessingFailed.Code, "The analysis had already failed.")
            ),
            _ => proceed(run),
        };

    private static JobDisposition Guard(
        Investigation investigation,
        DateTimeOffset now,
        Func<Investigation, JobDisposition> proceed
    )
    {
        switch (investigation.Status)
        {
            case InvestigationStatus.Completed:
                return JobDisposition.Complete;
            case InvestigationStatus.Cancelled:
                return JobDisposition.Cancel;
            case InvestigationStatus.Failed:
                return JobDisposition.Fail(
                    new JobError(
                        investigation.Failure?.Code ?? InvestigationErrors.ProcessingFailed.Code,
                        "The investigation had already failed."
                    )
                );
            default:
                break;
        }

        if (investigation.CancellationRequestedAt is null)
        {
            return proceed(investigation);
        }

        Ensure(investigation.Cancel(now));
        return JobDisposition.Cancel;
    }

    private static void Ensure(Result result)
    {
        if (result is Error error)
        {
            throw new InvalidOperationException(error.Description);
        }
    }
}
