namespace OpsPilot.DemoTelemetry;

internal sealed record ActiveIncident(string Id, DateTimeOffset StartedAt, DateTimeOffset EndsAt, TimeSpan Buildup);

internal abstract record TrafficEvent(DateTimeOffset Time);

internal sealed record RequestStarted(DateTimeOffset Time, string Service) : TrafficEvent(Time);

internal sealed record RequestEnded(DateTimeOffset Time, Endpoint Endpoint, int Status, TimeSpan Duration, string TraceId)
    : TrafficEvent(Time);

internal sealed record DependencyCalled(
    DateTimeOffset Time,
    string Service,
    string Dependency,
    TimeSpan Duration,
    bool Failed
) : TrafficEvent(Time);

internal sealed record JobEnded(DateTimeOffset Time, TimeSpan Duration) : TrafficEvent(Time);

internal sealed record PendingJobs(DateTimeOffset Time, int Count) : TrafficEvent(Time);

internal sealed record OrderFinished(DateTimeOffset Time, bool Created) : TrafficEvent(Time);

internal sealed record ResourcesSampled(DateTimeOffset Time, string Service, double CpuSeconds, long MemoryBytes)
    : TrafficEvent(Time);

internal sealed record LogLine(
    DateTimeOffset Time,
    string Service,
    string Level,
    string Message,
    string Operation
) : TrafficEvent(Time)
{
    public string? Route { get; init; }

    public int? Status { get; init; }

    public double? DurationMs { get; init; }

    public string? TraceId { get; init; }

    public string? SpanId { get; init; }

    public string? ErrorCode { get; init; }

    public string? Exception { get; init; }

    public int? SimilarSinceLast { get; init; }
}
