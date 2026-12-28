using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public static class ProcessingDecisions
{
    public const string AccessRevokedCode = "Jobs.AccessRevoked";
    public const string LeaseExpiredCode = "Jobs.LeaseExpired";

    public static JobDisposition Begin(Investigation investigation, DateTimeOffset now)
    {
        return Guard(investigation, now, () =>
        {
            if (investigation.Status == InvestigationStatus.Queued)
            {
                Ensure(investigation.StartEvidenceCollection(now));
            }

            return JobDisposition.Keep;
        });
    }

    public static JobDisposition EvidenceCollected(Investigation investigation, DateTimeOffset now)
    {
        return Guard(investigation, now, () =>
        {
            if (investigation.Status == InvestigationStatus.CollectingEvidence)
            {
                Ensure(investigation.StartAnalysis(now));
            }

            return JobDisposition.Complete;
        });
    }

    public static JobDisposition Analyzed(Investigation investigation, DateTimeOffset now)
    {
        return Guard(investigation, now, () =>
        {
            Ensure(investigation.Complete(now));
            return JobDisposition.Complete;
        });
    }

    public static JobDisposition AccessRevoked(Investigation investigation, DateTimeOffset now)
    {
        return Guard(investigation, now, () =>
        {
            Ensure(investigation.Cancel(now));
            return JobDisposition.CancelBecause(
                new JobError(AccessRevokedCode, "The user who started the job can no longer run investigations here.")
            );
        });
    }

    public static JobDisposition Failed(
        Investigation investigation,
        InvestigationFailure failure,
        JobError error,
        DateTimeOffset now
    )
    {
        return Guard(investigation, now, () =>
        {
            Ensure(investigation.Fail(failure, now));
            return JobDisposition.Fail(error);
        });
    }

    public static JobDisposition TransientFailure(
        Investigation investigation,
        ClaimedJob job,
        JobError error,
        TimeSpan delay,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(job);

        return job.Attempts >= job.MaxAttempts
            ? Failed(investigation, InvestigationFailure.From(InvestigationErrors.ProcessingFailed), error, now)
            : Guard(investigation, now, () => JobDisposition.Retry(error, now + delay));
    }

    public static JobDisposition Exhausted(Investigation investigation, DateTimeOffset now)
    {
        return Failed(
            investigation,
            InvestigationFailure.From(InvestigationErrors.ProcessingInterrupted),
            new JobError(LeaseExpiredCode, "The job lease expired after the last attempt."),
            now
        );
    }

    private static JobDisposition Guard(Investigation investigation, DateTimeOffset now, Func<JobDisposition> proceed)
    {
        ArgumentNullException.ThrowIfNull(investigation);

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
            return proceed();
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
