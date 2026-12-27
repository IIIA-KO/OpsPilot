namespace OpsPilot.Integrations.Abstractions;

public sealed record LogEntry(DateTimeOffset Timestamp, string Message, IReadOnlyDictionary<string, string> Labels);

public sealed record LogSignalResult(string Query, IReadOnlyList<LogEntry> Entries, bool IsTruncated);
