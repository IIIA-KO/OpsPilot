using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;
using OpsPilot.Application.Jobs;

namespace OpsPilot.Worker.Jobs;

internal sealed partial class JobProcessingService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JobRunner _runner;
    private readonly JobOptions _options;
    private readonly DemoOptions _demo;
    private readonly WorkerTimings _timings;
    private readonly JobLoopHeartbeat _heartbeat;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<JobProcessingService> _logger;

    public JobProcessingService(
        IServiceScopeFactory scopeFactory,
        JobRunner runner,
        JobOptions options,
        DemoOptions demo,
        WorkerTimings timings,
        JobLoopHeartbeat heartbeat,
        TimeProvider timeProvider,
        ILogger<JobProcessingService> logger
    )
    {
        this._scopeFactory = scopeFactory;
        this._runner = runner;
        this._options = options;
        this._demo = demo;
        this._timings = timings;
        this._heartbeat = heartbeat;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var jobs = new CancellationTokenSource(Timeout.InfiniteTimeSpan, this._timeProvider);
        await using CancellationTokenRegistration grace =
            stoppingToken.Register(() => jobs.CancelAfter(this._timings.GracePeriod));

        List<Task> running = [];
        int failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            this._heartbeat.Beat();
            running.RemoveAll(task => task.IsCompleted);
            try
            {
                if (running.Count >= this._options.MaximumConcurrentJobs)
                {
                    // Bounded, so that the loop keeps beating while long jobs fill every slot.
                    Task slot = Task.WhenAny(running).WaitAsync(this.PollingDelay(0), this._timeProvider, stoppingToken);
                    await slot.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    continue;
                }

                DateTimeOffset claimedAt = this._timeProvider.GetUtcNow();
                ClaimedJob? job = await this.ClaimAsync(claimedAt, stoppingToken);
                failures = 0;
                if (job is not null)
                {
                    if (stoppingToken.IsCancellationRequested)
                    {
                        await this._runner.ReleaseAsync(job);
                    }
                    else
                    {
                        running.Add(this._runner.RunAsync(job, claimedAt, jobs.Token));
                    }

                    continue;
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                failures++;
                LogPollingFailed(this._logger, failures, exception);
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }

            await Task.Delay(this.PollingDelay(failures), this._timeProvider, stoppingToken)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        running.RemoveAll(task => task.IsCompleted);
        LogStopping(this._logger, running.Count);
        await Task.WhenAll(running);
    }

    private async Task<ClaimedJob?> ClaimAsync(DateTimeOffset now, CancellationToken stoppingToken)
    {
        // A job left in the database would reach the telemetry sources or a paid AI, which recordings never do.
        if (this._demo.IsRecorded)
        {
            return null;
        }

        // Not the stopping token itself: a claim cancelled after its commit would strand the job until the lease ends.
        using var claim = new CancellationTokenSource(Timeout.InfiniteTimeSpan, this._timeProvider);
        await using CancellationTokenRegistration stop =
            stoppingToken.Register(() => claim.CancelAfter(this._timings.ClaimStopTimeout));

        await using AsyncServiceScope scope = this._scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IJobQueue>().ClaimAsync(
            Environment.MachineName,
            TimeSpan.FromSeconds(this._options.LeaseDurationSeconds),
            now,
            claim.Token
        );
    }

    private TimeSpan PollingDelay(int failures)
    {
        var interval = TimeSpan.FromMilliseconds(this._options.PollingIntervalMilliseconds);
        if (failures == 0)
        {
            return interval;
        }

        double backoff = Math.Min(
            interval.TotalMilliseconds * Math.Pow(2, failures - 1),
            this._timings.MaximumPollingBackoff.TotalMilliseconds
        );

        return TimeSpan.FromMilliseconds(Math.Max(backoff, interval.TotalMilliseconds));
    }

    [LoggerMessage(LogLevel.Error, "Polling for jobs failed {Failures} time(s) in a row; trying again later.")]
    private static partial void LogPollingFailed(ILogger logger, int failures, Exception exception);

    [LoggerMessage(LogLevel.Information, "Stopped claiming jobs; waiting for {RunningJobs} running job(s).")]
    private static partial void LogStopping(ILogger logger, int runningJobs);
}
