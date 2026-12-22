namespace OpsPilot.Domain.Investigations;

public enum InvestigationStatus
{
    Draft = 0,
    Queued = 1,
    CollectingEvidence = 2,
    Analyzing = 3,
    Completed = 4,
    Failed = 5,
    Cancelled = 6,
}
