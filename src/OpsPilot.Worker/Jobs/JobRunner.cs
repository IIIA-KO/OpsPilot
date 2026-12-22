using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;

namespace OpsPilot.Worker.Jobs;

internal sealed partial class JobRunner
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JobOptions _options;
    private readonly WorkerTimings _timings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<JobRunner> _logger;

    public JobRunner(
        IServiceScopeFactory scopeFactory,
        JobOptions options,
        WorkerTimings timings,
        TimeProvider timeProvider,
        ILogger<JobRunner> logger
    )
    {
        this._scopeFactory = scopeFactory;
        this._options = options;
        this._timings = timings;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    private TimeSpan LeaseDuration => TimeSpan.FromSeconds(this._options.LeaseDurationSeconds);

    public async Task RunAsync(ClaimedJob job, DateTimeOffset claimedAt, CancellationToken shutdown)
    {
        // Yields so that a step running synchronously cannot hold back the claim loop.
        await Task.Yield();

        long started = this._timeProvider.GetTimestamp();
        LogStarted(this._logger, job.Id, job.InvestigationId, job.WorkspaceId, job.Attempts);

        using var interruption = new CancellationTokenSource(Timeout.InfiniteTimeSpan, this._timeProvider);
        interruption.CancelAfter(this.LeaseRemaining(claimedAt));
        using var finished = new CancellationTokenSource();
        Task heartbeat = this.HeartbeatAsync(job, interruption, finished.Token);
        bool release = false;

        try
        {
            ProcessingResult result = await this.HandleAsync(job, interruption.Token, shutdown);
            LogFinished(
                this._logger,
                result.Outcome is ProcessingOutcome.Completed or ProcessingOutcome.Cancelled
                    ? LogLevel.Information
                    : LogLevel.Warning,
                job.Id,
                job.InvestigationId,
                job.WorkspaceId,
                job.Attempts,
                result.Outcome,
                this.ElapsedMilliseconds(started),
                result.Exception
            );
        }
        catch (Exception) when (shutdown.IsCancellationRequested)
        {
            release = true;
        }
        catch (Exception exception)
        {
            LogUnrecorded(
                this._logger,
                job.Id,
                job.InvestigationId,
                job.WorkspaceId,
                job.Attempts,
                this.ElapsedMilliseconds(started),
                exception
            );
        }
        finally
        {
            await finished.CancelAsync();
            await heartbeat;
        }

        if (release)
        {
            await this.ReleaseAsync(job);
        }
    }

    public async Task ReleaseAsync(ClaimedJob job)
    {
        try
        {
            using var timeout = new CancellationTokenSource(this._timings.ReleaseTimeout, this._timeProvider);
            await using AsyncServiceScope scope = this._scopeFactory.CreateAsyncScope();
            bool released = await scope.ServiceProvider.GetRequiredService<IJobQueue>()
                .ReleaseAsync(job, this._timeProvider.GetUtcNow(), timeout.Token);
            LogReleased(this._logger, job.Id, job.InvestigationId, job.WorkspaceId, job.Attempts, released);
        }
        catch (Exception exception)
        {
            LogReleaseFailed(this._logger, job.Id, job.InvestigationId, job.WorkspaceId, job.Attempts, exception);
        }
    }

    private async Task<ProcessingResult> HandleAsync(
        ClaimedJob job,
        CancellationToken interruption,
        CancellationToken shutdown
    )
    {
        await using AsyncServiceScope scope = this._scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ProcessInvestigationHandler>()
            .HandleAsync(job, interruption, shutdown);
    }

    private async Task HeartbeatAsync(
        ClaimedJob job,
        CancellationTokenSource interruption,
        CancellationToken finished
    )
    {
        var interval = TimeSpan.FromSeconds(this._options.HeartbeatIntervalSeconds);
        bool cancelling = false;

        while (true)
        {
            await Task.Delay(interval, this._timeProvider, finished)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            if (finished.IsCancellationRequested || interruption.IsCancellationRequested && !cancelling)
            {
                return;
            }

            try
            {
                DateTimeOffset now = this._timeProvider.GetUtcNow();
                using var timeout = new CancellationTokenSource(this.LeaseDuration, this._timeProvider);
                using var call = CancellationTokenSource.CreateLinkedTokenSource(finished, timeout.Token);
                await using AsyncServiceScope scope = this._scopeFactory.CreateAsyncScope();
                HeartbeatResult result = await scope.ServiceProvider.GetRequiredService<IJobQueue>()
                    .HeartbeatAsync(job, this.LeaseDuration, now, call.Token);

                if (!result.LeaseHeld)
                {
                    LogLeaseNotHeld(this._logger, job.Id, job.InvestigationId, job.WorkspaceId, job.Attempts);
                    await interruption.CancelAsync();
                    return;
                }

                if (result.CancellationRequested)
                {
                    cancelling = true;
                    await interruption.CancelAsync();
                }
                else
                {
                    interruption.CancelAfter(this.LeaseRemaining(now));
                }
            }
            catch (Exception exception) when (!finished.IsCancellationRequested)
            {
                LogHeartbeatFailed(this._logger, job.Id, job.InvestigationId, job.WorkspaceId, job.Attempts, exception);
            }
            catch (Exception) when (finished.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private TimeSpan LeaseRemaining(DateTimeOffset renewedAt)
    {
        TimeSpan remaining = renewedAt + this.LeaseDuration - this._timeProvider.GetUtcNow();

        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private long ElapsedMilliseconds(long started) =>
        (long)this._timeProvider.GetElapsedTime(started).TotalMilliseconds;

    [LoggerMessage(
        LogLevel.Information,
        "Job {JobId} started: investigation {InvestigationId}, workspace {WorkspaceId}, attempt {Attempt}."
    )]
    private static partial void LogStarted(
        ILogger logger,
        Guid jobId,
        Guid investigationId,
        Guid workspaceId,
        int attempt
    );

    [LoggerMessage(
        Message = "Job {JobId} finished: investigation {InvestigationId}, workspace {WorkspaceId}, attempt {Attempt}, outcome {Outcome}, {DurationMs} ms."
    )]
    private static partial void LogFinished(
        ILogger logger,
        LogLevel level,
        Guid jobId,
        Guid investigationId,
        Guid workspaceId,
        int attempt,
        ProcessingOutcome outcome,
        long durationMs,
        Exception? exception
    );

    [LoggerMessage(
        LogLevel.Error,
        "Job {JobId} could not record its outcome: investigation {InvestigationId}, workspace {WorkspaceId}, attempt {Attempt}, {DurationMs} ms."
    )]
    private static partial void LogUnrecorded(
        ILogger logger,
        Guid jobId,
        Guid investigationId,
        Guid workspaceId,
        int attempt,
        long durationMs,
        Exception exception
    );

    [LoggerMessage(
        LogLevel.Information,
        "Job {JobId} interrupted by shutdown: investigation {InvestigationId}, workspace {WorkspaceId}, attempt {Attempt}, released {Released}."
    )]
    private static partial void LogReleased(
        ILogger logger,
        Guid jobId,
        Guid investigationId,
        Guid workspaceId,
        int attempt,
        bool released
    );

    [LoggerMessage(
        LogLevel.Error,
        "Job {JobId} could not be released: investigation {InvestigationId}, workspace {WorkspaceId}, attempt {Attempt}."
    )]
    private static partial void LogReleaseFailed(
        ILogger logger,
        Guid jobId,
        Guid investigationId,
        Guid workspaceId,
        int attempt,
        Exception exception
    );

    [LoggerMessage(
        LogLevel.Information,
        "Job {JobId} no longer holds its lease: investigation {InvestigationId}, workspace {WorkspaceId}, attempt {Attempt}."
    )]
    private static partial void LogLeaseNotHeld(
        ILogger logger,
        Guid jobId,
        Guid investigationId,
        Guid workspaceId,
        int attempt
    );

    [LoggerMessage(
        LogLevel.Warning,
        "Heartbeat of job {JobId} failed: investigation {InvestigationId}, workspace {WorkspaceId}, attempt {Attempt}."
    )]
    private static partial void LogHeartbeatFailed(
        ILogger logger,
        Guid jobId,
        Guid investigationId,
        Guid workspaceId,
        int attempt,
        Exception exception
    );
}
