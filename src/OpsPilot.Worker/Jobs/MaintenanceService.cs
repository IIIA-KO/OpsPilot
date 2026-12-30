using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Demo;

namespace OpsPilot.Worker.Jobs;

internal sealed partial class MaintenanceService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WorkerTimings _timings;
    private readonly RetentionOptions _retention;
    private readonly DemoOptions _demo;
    private readonly IDemoRecordings _recordings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<MaintenanceService> _logger;

    public MaintenanceService(
        IServiceScopeFactory scopeFactory,
        WorkerTimings timings,
        IOptions<RetentionOptions> retention,
        DemoOptions demo,
        IDemoRecordings recordings,
        TimeProvider timeProvider,
        ILogger<MaintenanceService> logger
    )
    {
        this._scopeFactory = scopeFactory;
        this._timings = timings;
        this._retention = retention.Value;
        this._demo = demo;
        this._recordings = recordings;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await this.RunAsync<IJobQueue>(
                "exhausted job sweep",
                (queue, now) => queue.SweepExhaustedAsync(now, stoppingToken),
                stoppingToken
            );
            await this.RunAsync<IIdempotencyStore>(
                "idempotency cleanup",
                (store, now) => store.RemoveExpiredAsync(now, stoppingToken),
                stoppingToken
            );
            await this.RunAsync<ISessionStore>(
                "session cleanup",
                (store, _) => store.RemoveExpiredAsync(stoppingToken),
                stoppingToken
            );
            await this.RunAsync<IWorkspaceInvitations>(
                "invitation cleanup",
                (invitations, _) => invitations.RemoveExpiredAsync(stoppingToken),
                stoppingToken
            );
            await this.RunAsync<IJobQueue>(
                "finished job cleanup",
                (queue, now) => queue.RemoveFinishedAsync(now.AddDays(-this._retention.FinishedJobsDays), stoppingToken),
                stoppingToken
            );
            await this.RunAsync<IEvidenceRepository>(
                "evidence cleanup",
                (evidence, now) => evidence.RemoveOfFinishedInvestigationsAsync(
                    now.AddDays(-this._retention.EvidenceDays),
                    // Recordings keep their old dates and stay for good.
                    this._demo.IsRecorded ? [.. this._recordings.List.Select(x => x.InvestigationId)] : [],
                    stoppingToken
                ),
                stoppingToken
            );
            await this.RunAsync<IAuditCleanup>(
                "audit event cleanup",
                (audit, now) => audit.RemoveOlderThanAsync(now.AddDays(-this._retention.AuditEventsDays), stoppingToken),
                stoppingToken
            );

            if (this._demo.IsLive)
            {
                await this.RunAsync<IDemoStore>(
                    "demo investigation cleanup",
                    (store, now) => store.RemoveInvestigationsAsync(
                        now.AddHours(-this._demo.KeepInvestigationsHours),
                        stoppingToken
                    ),
                    stoppingToken
                );
            }

            await Task.Delay(this._timings.MaintenanceInterval, this._timeProvider, stoppingToken);
        }
    }

    private async Task RunAsync<TService>(
        string task,
        Func<TService, DateTimeOffset, Task<int>> run,
        CancellationToken stoppingToken
    )
        where TService : notnull
    {
        try
        {
            await using AsyncServiceScope scope = this._scopeFactory.CreateAsyncScope();
            int affected = await run(scope.ServiceProvider.GetRequiredService<TService>(), this._timeProvider.GetUtcNow());
            if (affected > 0)
            {
                LogDone(this._logger, task, affected);
            }
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            LogFailed(this._logger, task, exception);
        }
    }

    [LoggerMessage(LogLevel.Information, "Maintenance {Task} handled {Count} record(s).")]
    private static partial void LogDone(ILogger logger, string task, int count);

    [LoggerMessage(LogLevel.Error, "Maintenance {Task} failed; trying again at the next interval.")]
    private static partial void LogFailed(ILogger logger, string task, Exception exception);
}
