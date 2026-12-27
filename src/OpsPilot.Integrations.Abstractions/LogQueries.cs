namespace OpsPilot.Integrations.Abstractions;

public sealed record LogQuery(string Query, QueryTimeRange TimeRange, int Limit);

public sealed record LogEntry(DateTimeOffset Timestamp, string Message, IReadOnlyDictionary<string, string> Labels);

public sealed record LogQueryResult(IReadOnlyList<LogEntry> Entries, bool IsTruncated);
