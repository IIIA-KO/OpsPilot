using OpsPilot.Application.Evidence;

namespace OpsPilot.Application.Analysis;

// Lowers a rating that the evidence cannot carry, instead of asking for a correction: a model that is told the rule
// can satisfy it by leaving out what speaks against its answer.
internal static class ConfidenceLimits
{
    public static AnalysisReport Apply(AnalysisReport report, InvestigationContext context)
    {
        List<ConfidenceChange> changes = [];
        Hypothesis[] hypotheses = [.. report.Hypotheses.Select(x => Limit(x, report, context, changes))];

        Rating highest = hypotheses.Select(x => x.Confidence).DefaultIfEmpty(Rating.Low).Max();
        ConfidenceAssessment overall = report.OverallConfidence;
        if (overall.Level > highest)
        {
            string reason = hypotheses.Length == 0 ? "The report names no cause." : "No cause in the report is rated higher.";
            changes.Add(new ConfidenceChange(null, overall.Level, highest, reason));
            overall = overall with { Level = highest };
        }

        return changes.Count == 0
            ? report
            : report with { Hypotheses = hypotheses, OverallConfidence = overall, ConfidenceChanges = changes };
    }

    private static Hypothesis Limit(Hypothesis hypothesis, AnalysisReport report, InvestigationContext context, List<ConfidenceChange> changes)
    {
        (Rating limit, string reason) = Highest(hypothesis, report, context);
        if (hypothesis.Confidence <= limit)
        {
            return hypothesis;
        }

        changes.Add(new ConfidenceChange(hypothesis.Id, hypothesis.Confidence, limit, reason));

        return hypothesis with { Confidence = limit };
    }

    private static (Rating Limit, string Reason) Highest(Hypothesis hypothesis, AnalysisReport report, InvestigationContext context)
    {
        Guid[] support = [.. hypothesis.SupportingEvidenceIds.Distinct()];
        if (support.All(context.MetricIds.Contains))
        {
            return support.Length < 2
                ? (Rating.Low, "Only one metric supports it, and a metric shows a symptom, not a cause.")
                : (Rating.Medium, "Only metrics support it, and they show symptoms, not a cause.");
        }

        if (support.Length < 2)
        {
            return (Rating.Medium, "Only one piece of evidence supports it.");
        }

        if (hypothesis.ContradictingEvidenceIds.Count > 0)
        {
            return (Rating.Medium, "Some evidence speaks against it.");
        }

        // Every analysis has gaps. A report that names none was not checked critically.
        if (report.MissingInformation.Count + report.Limitations.Count == 0)
        {
            return (Rating.Medium, "The report does not name anything that is missing or uncertain.");
        }

        return context.IsIncomplete
            ? (Rating.Medium, "A part of the evidence is missing.")
            : (Rating.High, string.Empty);
    }
}
