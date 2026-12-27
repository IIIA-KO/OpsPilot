using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Prometheus;

internal sealed record InstantMetricQuery(string Query, DateTimeOffset Time);

internal sealed record RangeMetricQuery(string Query, QueryTimeRange TimeRange, TimeSpan Step);

internal sealed record MetricQueryResult(IReadOnlyList<MetricSeries> Series, bool IsTruncated);
