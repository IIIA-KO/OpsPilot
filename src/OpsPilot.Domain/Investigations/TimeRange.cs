namespace OpsPilot.Domain.Investigations;

public sealed record TimeRange
{
    private TimeRange(DateTimeOffset from, DateTimeOffset to)
    {
        this.From = from;
        this.To = to;
    }

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    public static Result<TimeRange> Create(DateTimeOffset from, DateTimeOffset to, TimeSpan maximumDuration)
    {
        from = Normalize(from);
        to = Normalize(to);

        if (from >= to)
        {
            return InvestigationErrors.InvalidTimeRange;
        }

        if (to - from > maximumDuration)
        {
            return InvestigationErrors.TimeRangeTooLong(maximumDuration);
        }

        return new TimeRange(from, to);
    }

    private static DateTimeOffset Normalize(DateTimeOffset value) =>
        new(value.UtcTicks - value.UtcTicks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
}
