using OpsPilot.Domain.Investigations;

namespace OpsPilot.Api.Investigations;

internal static class InvestigationStatusMapping
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";

    public static string ToApi(InvestigationStatus status) =>
        status switch
        {
            InvestigationStatus.Draft or InvestigationStatus.Queued => Pending,
            InvestigationStatus.CollectingEvidence or InvestigationStatus.Analyzing => Running,
            InvestigationStatus.Completed => Completed,
            InvestigationStatus.Failed => Failed,
            InvestigationStatus.Cancelled => Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static InvestigationStatus[]? FromApi(string status) =>
        status.ToUpperInvariant() switch
        {
            "PENDING" => [InvestigationStatus.Draft, InvestigationStatus.Queued],
            "RUNNING" => [InvestigationStatus.CollectingEvidence, InvestigationStatus.Analyzing],
            "COMPLETED" => [InvestigationStatus.Completed],
            "FAILED" => [InvestigationStatus.Failed],
            "CANCELLED" => [InvestigationStatus.Cancelled],
            _ => null,
        };
}
