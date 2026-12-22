namespace OpsPilot.Domain.Investigations;

public static class InvestigationTransitions
{
    public static bool IsAllowed(InvestigationStatus from, InvestigationStatus to) =>
        (from, to) switch
        {
            (InvestigationStatus.Draft, InvestigationStatus.Queued) => true,
            (InvestigationStatus.Draft, InvestigationStatus.Cancelled) => true,
            (InvestigationStatus.Queued, InvestigationStatus.CollectingEvidence) => true,
            (InvestigationStatus.Queued, InvestigationStatus.Failed) => true,
            (InvestigationStatus.Queued, InvestigationStatus.Cancelled) => true,
            (InvestigationStatus.CollectingEvidence, InvestigationStatus.Analyzing) => true,
            (InvestigationStatus.CollectingEvidence, InvestigationStatus.Failed) => true,
            (InvestigationStatus.CollectingEvidence, InvestigationStatus.Cancelled) => true,
            (InvestigationStatus.Analyzing, InvestigationStatus.Completed) => true,
            (InvestigationStatus.Analyzing, InvestigationStatus.Failed) => true,
            (InvestigationStatus.Analyzing, InvestigationStatus.Cancelled) => true,
            (InvestigationStatus.Failed, InvestigationStatus.Queued) => true,
            _ => false,
        };
}
