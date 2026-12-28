using System.Text.Json;
using OpsPilot.AI.Abstractions;

namespace OpsPilot.Application.Analysis;

internal sealed record CheckedReport(AnalysisReport? Report, IReadOnlyList<string> Problems);

internal static class AnalysisReportReader
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new UtcTimeConverter() },
    };

    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    private static readonly AnalysisSchema Schema = new(AnalysisPrompt.ResponseSchema);

    public static CheckedReport Read(string text, IReadOnlyCollection<Guid> evidenceIds)
    {
        ArgumentNullException.ThrowIfNull(evidenceIds);

        try
        {
            using var document = JsonDocument.Parse(text, Strict);
            IReadOnlyList<string> problems = Schema.Check(document.RootElement);
            if (problems.Count > 0)
            {
                return new CheckedReport(null, problems);
            }

            AnalysisReport report = document.RootElement.Deserialize<AnalysisReport>(Options)!;
            problems = [.. References(report, evidenceIds.ToHashSet())];

            return new CheckedReport(problems.Count == 0 ? report : null, problems);
        }
        // A property name with half of a surrogate pair is an InvalidOperationException.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return new CheckedReport(null, ["$: is not valid JSON"]);
        }
    }

    public static string Serialize(AnalysisReport report) => JsonSerializer.Serialize(report, Options);

    public static AnalysisReport Restore(string content) => JsonSerializer.Deserialize<AnalysisReport>(content, Options)!;

    private static IEnumerable<string> References(AnalysisReport report, HashSet<Guid> known)
    {
        (string Path, IReadOnlyList<Guid> Ids)[] citations =
        [
            .. report.Impact.Select((x, i) => ($"$.impact[{i}].evidenceIds", x.EvidenceIds)),
            .. report.Timeline.Select((x, i) => ($"$.timeline[{i}].evidenceIds", x.EvidenceIds)),
            .. report.Findings.Select((x, i) => ($"$.findings[{i}].evidenceIds", x.EvidenceIds)),
            .. report.Hypotheses.Select((x, i) => ($"$.hypotheses[{i}].supportingEvidenceIds", x.SupportingEvidenceIds)),
            .. report.Hypotheses.Select((x, i) => ($"$.hypotheses[{i}].contradictingEvidenceIds", x.ContradictingEvidenceIds)),
            .. report.Correlations.Select((x, i) => ($"$.correlations[{i}].evidenceIds", x.EvidenceIds)),
            .. report.RecommendedActions.Select((x, i) => ($"$.recommendedActions[{i}].evidenceIds", x.EvidenceIds)),
        ];
        foreach ((string path, IReadOnlyList<Guid> ids) in citations)
        {
            foreach (Guid id in ids.Where(x => !known.Contains(x)).Distinct())
            {
                yield return $"{path}: cites {id}, which is not in the evidence array";
            }
        }

        for (int i = 0; i < report.Correlations.Count; i++)
        {
            if (report.Correlations[i].EvidenceIds.Distinct().Count() < 2)
            {
                yield return $"$.correlations[{i}].evidenceIds: needs at least 2 different items, otherwise remove the correlation";
            }
        }

        for (int i = 0; i < report.Hypotheses.Count; i++)
        {
            Hypothesis hypothesis = report.Hypotheses[i];
            if (hypothesis.SupportingEvidenceIds.Intersect(hypothesis.ContradictingEvidenceIds).Any())
            {
                yield return $"$.hypotheses[{i}]: cites the same item as supporting and contradicting";
            }
        }

        HashSet<string> hypotheses = [.. report.Hypotheses.Select(x => x.Id)];
        if (hypotheses.Count < report.Hypotheses.Count)
        {
            yield return "$.hypotheses: two hypotheses have the same id";
        }

        for (int i = 0; i < report.RecommendedActions.Count; i++)
        {
            if (!report.RecommendedActions[i].RelatedHypothesisIds.All(hypotheses.Contains))
            {
                yield return $"$.recommendedActions[{i}].relatedHypothesisIds: names a hypothesis that does not exist";
            }
        }
    }
}
