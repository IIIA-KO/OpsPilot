namespace OpsPilot.Application.Analysis;

public sealed record LikelyCause(
    string Id,
    string Title,
    string Description,
    string Reasoning,
    Rating Confidence,
    IReadOnlyList<Guid> SupportingEvidenceIds,
    IReadOnlyList<Guid> ContradictingEvidenceIds,
    IReadOnlyList<string> WouldConfirm,
    IReadOnlyList<string> WouldDisprove
);

public sealed record RcaDraft(
    string Notice,
    string Overview,
    IReadOnlyList<ImpactEntry> Impact,
    IReadOnlyList<TimelineEntry> Timeline,
    IReadOnlyList<Finding> Findings,
    LikelyCause? LikelyCause,
    IReadOnlyList<Hypothesis> OtherPossibleCauses,
    IReadOnlyList<RecommendedAction> ProposedFixes,
    IReadOnlyList<RecommendedAction> NextSteps,
    IReadOnlyList<MissingInformation> OpenQuestions,
    IReadOnlyList<string> Limitations,
    IReadOnlyList<ConfidenceChange> ConfidenceChanges
)
{
    private const string DraftNotice =
        "Draft written by an AI model. The cause is likely, not confirmed. Check it against the evidence before you use it.";

    public static RcaDraft From(AnalysisReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        Hypothesis[] ranked = [.. report.Hypotheses.OrderByDescending(x => x.Confidence)];
        ILookup<bool, RecommendedAction> actions = report.RecommendedActions
            .OrderByDescending(x => x.Priority)
            .ToLookup(x => x.Type is ActionType.Mitigation or ActionType.Prevention);

        return new RcaDraft(
            DraftNotice,
            report.Summary,
            report.Impact,
            [.. report.Timeline.OrderBy(x => x.Time)],
            report.Findings,
            ranked is [Hypothesis top, ..]
                ? new LikelyCause(
                    top.Id,
                    top.Title,
                    top.Description,
                    top.Reasoning,
                    top.Confidence,
                    top.SupportingEvidenceIds,
                    top.ContradictingEvidenceIds,
                    top.WouldConfirm,
                    top.WouldDisprove
                )
                : null,
            [.. ranked.Skip(1)],
            [.. actions[true]],
            [.. actions[false]],
            report.MissingInformation,
            report.Limitations,
            report.ConfidenceChanges
        );
    }
}
