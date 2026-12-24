using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Abstractions;

public interface IJobQueue
{
    Task<ClaimedJob?> ClaimAsync(
        string workerName,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<HeartbeatResult> HeartbeatAsync(
        ClaimedJob job,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<JobWriteResult> WriteAsync(
        ClaimedJob job,
        Func<Investigation, JobDisposition> decide,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    Task<bool> ReleaseAsync(ClaimedJob job, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> SweepExhaustedAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> RemoveFinishedAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
