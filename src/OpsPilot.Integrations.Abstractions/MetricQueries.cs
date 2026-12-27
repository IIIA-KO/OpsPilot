namespace OpsPilot.Integrations.Abstractions;

public sealed record InstantMetricQuery(string Query, DateTimeOffset Time);

public sealed record RangeMetricQuery(string Query, QueryTimeRange TimeRange, TimeSpan Step);

// Prometheus reports missing or unbounded values as NaN and infinity, so Value can be either.
public sealed record MetricSample(DateTimeOffset Timestamp, double Value);

public sealed record MetricSeries(
    string? MetricName,
    IReadOnlyDictionary<string, string> Labels,
    IReadOnlyList<MetricSample> Samples
);

public sealed record MetricQueryResult(IReadOnlyList<MetricSeries> Series, bool IsTruncated);
