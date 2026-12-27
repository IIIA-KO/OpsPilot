namespace OpsPilot.Integrations.Abstractions;

public sealed record QueryTimeRange
{
    public QueryTimeRange(DateTimeOffset start, DateTimeOffset end)
    {
        this.Start = start.ToUniversalTime();
        this.End = end.ToUniversalTime();
    }

    public DateTimeOffset Start { get; }

    public DateTimeOffset End { get; }

    public TimeSpan Duration => this.End - this.Start;
}
