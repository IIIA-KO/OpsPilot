using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Loki;

internal sealed record LogQuery(string Query, QueryTimeRange TimeRange, int Limit);

internal sealed record LogQueryResult(IReadOnlyList<LogEntry> Entries, bool IsTruncated);
