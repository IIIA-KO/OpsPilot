namespace OpsPilot.Application.Jobs;

public sealed class JobOptions
{
    public const string SectionName = "BackgroundJobs";

    private const int MaximumSeconds = 24 * 60 * 60;

    public int PollingIntervalMilliseconds { get; init; } = 1000;

    public int MaximumConcurrentJobs { get; init; } = 3;

    public int MaximumConcurrentJobsPerWorkspace { get; init; } = 2;

    public int LeaseDurationSeconds { get; init; } = 120;

    public int HeartbeatIntervalSeconds { get; init; } = 10;

    public int MaximumAttempts { get; init; } = 3;

    public int InitialRetryDelaySeconds { get; init; } = 5;

    public int MaximumRetryDelaySeconds { get; init; } = 300;

    public int ExecutionTimeLimitSeconds { get; init; } = 600;

    public int AnalysisMaximumAttempts { get; init; } = 3;

    public int AnalysisTimeLimitSeconds { get; init; } = 600;

    public bool IsValid =>
        this.PollingIntervalMilliseconds is > 0 and <= MaximumSeconds * 1000
        && this.MaximumConcurrentJobs > 0
        && this.MaximumConcurrentJobsPerWorkspace > 0
        && this.HeartbeatIntervalSeconds > 0
        && this.LeaseDurationSeconds > this.HeartbeatIntervalSeconds
        && this.LeaseDurationSeconds <= MaximumSeconds
        && this.MaximumAttempts > 0
        && this.InitialRetryDelaySeconds >= 0
        && this.MaximumRetryDelaySeconds >= this.InitialRetryDelaySeconds
        && this.MaximumRetryDelaySeconds <= MaximumSeconds
        && this.ExecutionTimeLimitSeconds is > 0 and <= MaximumSeconds
        && this.AnalysisMaximumAttempts > 0
        && this.AnalysisTimeLimitSeconds is > 0 and <= MaximumSeconds;
}
