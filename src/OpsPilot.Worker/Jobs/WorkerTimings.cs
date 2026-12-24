namespace OpsPilot.Worker.Jobs;

internal sealed record WorkerTimings
{
    public TimeSpan GracePeriod { get; init; } = TimeSpan.FromSeconds(15);

    public TimeSpan ReleaseTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan ClaimStopTimeout { get; init; } = TimeSpan.FromSeconds(3);

    // Longer than GracePeriod plus ReleaseTimeout, shorter than the 30 s stop_grace_period of Compose.
    public TimeSpan ShutdownTimeout { get; init; } = TimeSpan.FromSeconds(25);

    public TimeSpan MaintenanceInterval { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan MaximumPollingBackoff { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan LoopStallTimeout { get; init; } = TimeSpan.FromMinutes(2);
}
