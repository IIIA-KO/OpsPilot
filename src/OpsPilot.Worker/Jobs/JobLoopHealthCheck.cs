using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpsPilot.Application.Jobs;

namespace OpsPilot.Worker.Jobs;

internal sealed class JobLoopHealthCheck : IHealthCheck
{
    private readonly JobLoopHeartbeat _heartbeat;
    private readonly TimeSpan _limit;

    public JobLoopHealthCheck(JobLoopHeartbeat heartbeat, JobOptions options, WorkerTimings timings)
    {
        this._heartbeat = heartbeat;
        this._limit = timings.LoopStallTimeout + TimeSpan.FromMilliseconds(options.PollingIntervalMilliseconds);
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    ) =>
        Task.FromResult(this._heartbeat.Age <= this._limit
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The job loop has stopped advancing."));
}
