namespace OpsPilot.Integrations.Abstractions;

// Prometheus reports missing or unbounded values as NaN and infinity, so Value can be either.
public sealed record MetricSample(DateTimeOffset Timestamp, double Value);

public sealed record MetricSeries(
    string? MetricName,
    IReadOnlyDictionary<string, string> Labels,
    IReadOnlyList<MetricSample> Samples
);

public sealed record MetricSignalResult(
    string Query,
    string Unit,
    TimeSpan Step,
    IReadOnlyList<MetricSeries> Series,
    bool IsTruncated
);
