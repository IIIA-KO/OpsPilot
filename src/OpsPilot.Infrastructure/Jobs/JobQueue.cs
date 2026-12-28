using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Infrastructure.Jobs;

internal sealed class JobQueue : IJobQueue
{
    private const int MaximumConflictRetries = 5;
    private const int SweepBatchSize = 100;
    private const int CleanupBatchSize = 1000;

    private readonly OpsPilotDbContext _context;
    private readonly JobOptions _options;

    public JobQueue(OpsPilotDbContext context, JobOptions options)
    {
        this._context = context;
        this._options = options;
    }

    public async Task<ClaimedJob?> ClaimAsync(
        string workerName,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workerName);

        string suffix = $":{Guid.NewGuid():N}";
        string token = workerName[..Math.Min(workerName.Length, BackgroundJob.LeaseTokenMaxLength - suffix.Length)] +
                       suffix;
        DateTimeOffset lockedUntil = now + leaseDuration;

        List<BackgroundJob> claimed = await this._context.Jobs
            .FromSql($"""
                      WITH candidate AS (
                          SELECT j.id
                          FROM background_jobs AS j
                          WHERE j.attempts < j.max_attempts
                              AND (
                                  (j.status = 'Pending' AND (
                                      j.available_at <= {now}
                                      OR EXISTS (
                                          SELECT 1 FROM investigations AS i
                                          WHERE i.workspace_id = j.workspace_id
                                              AND i.id = j.investigation_id
                                              AND i.cancellation_requested_at IS NOT NULL)))
                                  OR (j.status = 'Processing' AND j.locked_until <= {now}))
                              AND (
                                  (SELECT count(*) FROM background_jobs AS r
                                   WHERE r.workspace_id = j.workspace_id
                                       AND r.status = 'Processing'
                                       AND r.locked_until > {now}) < {this._options.MaximumConcurrentJobsPerWorkspace}
                                  OR EXISTS (
                                      SELECT 1 FROM investigations AS i
                                      WHERE i.workspace_id = j.workspace_id
                                          AND i.id = j.investigation_id
                                          AND i.cancellation_requested_at IS NOT NULL))
                          ORDER BY LEAST(j.available_at, {now}), j.created_at
                          LIMIT 1
                          FOR UPDATE SKIP LOCKED
                      )
                      UPDATE background_jobs AS b
                      SET status = 'Processing',
                          locked_by = {token},
                          locked_until = {lockedUntil},
                          heartbeat_at = {now},
                          attempts = b.attempts + 1,
                          updated_at = {now}
                      FROM candidate
                      WHERE b.id = candidate.id
                      RETURNING b.*
                      """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        return claimed is [BackgroundJob job]
            ? new ClaimedJob(
                job.Id,
                job.JobType,
                job.WorkspaceId,
                job.InvestigationId,
                job.InitiatedByUserId,
                token,
                job.Attempts,
                job.MaxAttempts,
                job.AIProviderId
            )
            : null;
    }

    public async Task<HeartbeatResult> HeartbeatAsync(
        ClaimedJob job,
        TimeSpan leaseDuration,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(job);

        int renewed = await this.Leased(job).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.LockedUntil, now + leaseDuration)
                .SetProperty(x => x.HeartbeatAt, now)
                .SetProperty(x => x.UpdatedAt, now),
            cancellationToken
        );
        if (renewed == 0)
        {
            return new HeartbeatResult(false, false);
        }

        bool cancellationRequested = await this._context.Investigations.AnyAsync(
            x => x.WorkspaceId == job.WorkspaceId && x.Id == job.InvestigationId && x.CancellationRequestedAt != null,
            cancellationToken
        );

        return new HeartbeatResult(true, cancellationRequested);
    }

    public async Task<JobWriteResult> WriteAsync(
        ClaimedJob job,
        Func<JobSubject, JobDisposition> decide,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(decide);

        return await this.ApplyAsync(
            this.Leased(job),
            job.Id,
            job.WorkspaceId,
            job.InvestigationId,
            decide,
            now,
            cancellationToken
        );
    }

    public async Task<bool> ReleaseAsync(ClaimedJob job, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        int released = await this.Leased(job).ExecuteUpdateAsync(
            setters => setters
                .SetProperty(x => x.Status, BackgroundJobStatus.Pending)
                .SetProperty(x => x.Attempts, x => x.Attempts - 1)
                .SetProperty(x => x.AvailableAt, now)
                .SetProperty(x => x.LockedBy, (string?)null)
                .SetProperty(x => x.LockedUntil, (DateTimeOffset?)null)
                .SetProperty(x => x.HeartbeatAt, (DateTimeOffset?)null)
                .SetProperty(x => x.UpdatedAt, now),
            cancellationToken
        );

        return released == 1;
    }

    public async Task<int> SweepExhaustedAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var exhausted = await this.Exhausted(now)
            .OrderBy(x => x.LockedUntil)
            .Take(SweepBatchSize)
            .Select(x => new { x.Id, x.WorkspaceId, x.InvestigationId })
            .ToListAsync(cancellationToken);

        int swept = 0;
        foreach (var job in exhausted)
        {
            JobWriteResult result = await this.ApplyAsync(
                this.Exhausted(now).Where(x => x.Id == job.Id),
                job.Id,
                job.WorkspaceId,
                job.InvestigationId,
                subject => ProcessingDecisions.Exhausted(subject, now),
                now,
                cancellationToken
            );
            swept += result.LeaseHeld ? 1 : 0;
        }

        return swept;
    }

    public Task<int> RemoveFinishedAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        return this._context.Jobs
            .Where(x => x.Status != BackgroundJobStatus.Pending && x.Status != BackgroundJobStatus.Processing)
            .Where(x => x.CompletedAt < cutoff)
            .OrderBy(x => x.CompletedAt)
            .Take(CleanupBatchSize)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<BackgroundJob> Leased(ClaimedJob job)
    {
        return this._context.Jobs.Where(x =>
            x.Id == job.Id && x.LockedBy == job.LeaseToken && x.Status == BackgroundJobStatus.Processing
        );
    }

    private IQueryable<BackgroundJob> Exhausted(DateTimeOffset now)
    {
        return this._context.Jobs.Where(x =>
            x.Status == BackgroundJobStatus.Processing && x.LockedUntil <= now && x.Attempts >= x.MaxAttempts
        );
    }

    // The fenced update runs first, so it locks the job row before the investigation is read or written.
    private async Task<JobWriteResult> ApplyAsync(
        IQueryable<BackgroundJob> fence,
        Guid jobId,
        Guid workspaceId,
        Guid investigationId,
        Func<JobSubject, JobDisposition> decide,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        for (int attempt = 1; ; attempt++)
        {
            this._context.ChangeTracker.Clear();
            await using IDbContextTransaction transaction =
                await this._context.Database.BeginTransactionAsync(cancellationToken);

            int fenced = await fence.ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.UpdatedAt, now),
                cancellationToken
            );
            if (fenced == 0)
            {
                return JobWriteResult.LeaseLost;
            }

            BackgroundJob job = await this._context.Jobs.SingleAsync(x => x.Id == jobId, cancellationToken);
            Investigation investigation = await this._context.Investigations.SingleAsync(
                x => x.WorkspaceId == workspaceId && x.Id == investigationId,
                cancellationToken
            );

            AnalysisRun? run = job.JobType == JobType.ReanalyzeInvestigation
                ? await this._context.AnalysisRuns.SingleAsync(
                    x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId && x.JobId == jobId,
                    cancellationToken
                )
                : null;

            JobDisposition disposition = decide(new JobSubject(investigation, run));
            Apply(job, disposition, now);
            if (disposition.Kind == JobDispositionKind.Keep)
            {
                // Forces the version check, so that a cancellation at this moment is not missed.
                this._context.Entry(investigation).Property(x => x.UpdatedAt).IsModified = true;
            }

            try
            {
                await this._context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException) when (attempt < MaximumConflictRetries)
            {
                continue;
            }
            catch (DbUpdateConcurrencyException exception)
            {
                this._context.ChangeTracker.Clear();
                throw new TransientJobException("The investigation kept changing while the job was being updated.",
                    exception);
            }

            await transaction.CommitAsync(cancellationToken);
            this._context.ChangeTracker.Clear();

            return JobWriteResult.Written(disposition.Kind, investigation.Status);
        }
    }

    private static void Apply(BackgroundJob job, JobDisposition disposition, DateTimeOffset now)
    {
        if (disposition.Error is { } error)
        {
            job.LastErrorCode = error.Code;
            job.LastErrorMessage = error.Message;
        }

        switch (disposition.Kind)
        {
            case JobDispositionKind.Keep:
                return;
            case JobDispositionKind.Complete:
                job.Status = BackgroundJobStatus.Completed;
                job.CompletedAt = now;
                break;
            case JobDispositionKind.Cancel:
                job.Status = BackgroundJobStatus.Cancelled;
                job.CompletedAt = now;
                break;
            case JobDispositionKind.Fail:
                job.Status = BackgroundJobStatus.Failed;
                job.CompletedAt = now;
                break;
            case JobDispositionKind.Retry:
                job.Status = BackgroundJobStatus.Pending;
                job.AvailableAt = disposition.AvailableAt ?? now;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(disposition), disposition.Kind, null);
        }

        job.LockedBy = null;
        job.LockedUntil = null;
        job.HeartbeatAt = null;
    }
}
