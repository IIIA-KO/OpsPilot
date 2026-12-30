namespace OpsPilot.Application.Demo;

public sealed class DemoOptions
{
    public const string SectionName = "Demo";

    public bool Enabled { get; init; }

    public string IncidentServiceUrl { get; init; } = "http://demo-telemetry:8080";

    public string PrometheusUrl { get; init; } = "http://prometheus:9090";

    public string LokiUrl { get; init; } = "http://loki:3100";

    public int MaximumInvestigationsPerDay { get; init; } = 40;

    // At most 24: an investigation is linked to its run by an idempotency key, which lives that long.
    public int KeepInvestigationsHours { get; init; } = 24;

    public int RequestTimeoutSeconds { get; init; } = 5;
}
