namespace OpsPilot.Application.Investigations;

public sealed class InvestigationOptions
{
    public const string SectionName = "Investigations";

    public int MaximumTimeRangeHours { get; init; } = 24;

    public int DefaultPageSize { get; init; } = 20;

    public int MaximumPageSize { get; init; } = 100;

    public int MaximumPage { get; init; } = 10000;

    public int MaximumSearchLength { get; init; } = 200;
}
