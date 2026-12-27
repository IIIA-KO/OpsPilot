namespace OpsPilot.Worker.Jobs;

internal sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    private const int MaximumDays = 3650;

    public int FinishedJobsDays { get; init; } = 30;

    public int AuditEventsDays { get; init; } = 365;

    public int EvidenceDays { get; init; } = 90;

    public bool IsValid =>
        this.FinishedJobsDays is >= 1 and <= MaximumDays
        && this.AuditEventsDays is >= 1 and <= MaximumDays
        && this.EvidenceDays is >= 1 and <= MaximumDays;
}
