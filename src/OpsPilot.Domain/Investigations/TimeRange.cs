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
        if (from >= to)
        {
            return InvestigationErrors.InvalidTimeRange;
        }

        if (to - from > maximumDuration)
        {
            return InvestigationErrors.TimeRangeTooLong(maximumDuration);
        }

        return new TimeRange(from.ToUniversalTime(), to.ToUniversalTime());
    }
}
