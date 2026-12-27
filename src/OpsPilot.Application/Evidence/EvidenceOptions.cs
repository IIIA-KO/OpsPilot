using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Evidence;

public sealed class EvidenceOptions
{
    public const string SectionName = "Evidence";

    // Metric queries of an investigation whose integrations are all metric sources. Each query needs room for one item.
    private const int MaximumMetricQueries = Investigation.MaximumIntegrations * SourcePlan.MetricSignalCount;

    public int MaximumEvidenceItems { get; init; } = 200;

    public int MaximumLogEntries { get; init; } = 100;

    public int MaximumEvidencePayloadBytes { get; init; } = 1_048_576;

    public int MaximumSingleEvidenceItemBytes { get; init; } = 32_768;

    public int MaximumContextCharacters { get; init; } = 50_000;

    public int MaximumConcurrentSources { get; init; } = 3;

    public int MaximumRedactionSecondsPerQuery { get; init; } = 10;

    public bool IsValid =>
        this is
        {
            MaximumEvidenceItems: <= 10_000,
            MaximumLogEntries: >= Investigation.MaximumIntegrations,
            MaximumEvidencePayloadBytes: <= 104_857_600,
            MaximumSingleEvidenceItemBytes: >= 1024,
            MaximumContextCharacters: >= 40_000 and <= 1_000_000,
            MaximumConcurrentSources: >= 1 and <= Investigation.MaximumIntegrations,
            MaximumRedactionSecondsPerQuery: >= 1 and <= 60,
        }
        && this.MaximumEvidenceItems - MaximumMetricQueries >= this.MaximumLogEntries
        && this.MaximumEvidencePayloadBytes / MaximumMetricQueries >= this.MaximumSingleEvidenceItemBytes;
}
