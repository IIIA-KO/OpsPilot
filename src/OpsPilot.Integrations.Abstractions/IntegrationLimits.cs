namespace OpsPilot.Integrations.Abstractions;

public sealed class IntegrationLimits
{
    public const string SectionName = "Integrations";

    public int DefaultTimeoutSeconds { get; init; } = 30;

    public int MaximumTimeoutSeconds { get; init; } = 120;

    public int ConnectionTestTimeoutSeconds { get; init; } = 10;

    public int MaximumConcurrentRequests { get; init; } = 10;

    public int MaximumResponseBytes { get; init; } = 5_242_880;

    public int MaximumPerWorkspace { get; init; } = 50;

    public int MaximumQueryRangeHours { get; init; } = 24;

    public int MaximumSeries { get; init; } = 200;

    public int MaximumSamplesPerSeries { get; init; } = 1000;

    public int MaximumLogEntries { get; init; } = 500;

    public bool IsValid =>
        this is
        {
            DefaultTimeoutSeconds: >= 1,
            MaximumTimeoutSeconds: <= 600,
            ConnectionTestTimeoutSeconds: >= 1 and <= 60,
            MaximumConcurrentRequests: >= 1 and <= 1000,
            MaximumResponseBytes: >= 1024 and <= 104_857_600,
            MaximumPerWorkspace: >= 1 and <= 1000,
            MaximumQueryRangeHours: >= 1 and <= 744,
            MaximumSeries: >= 1 and <= 10_000,
            MaximumSamplesPerSeries: >= 1 and <= 11_000,
            MaximumLogEntries: >= 1 and <= 4999,
        }
        && this.DefaultTimeoutSeconds <= this.MaximumTimeoutSeconds;
}
