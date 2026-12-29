using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Security;

namespace OpsPilot.Application.Analysis;

internal sealed record CheckedReport(AnalysisReport? Report, IReadOnlyList<string> Problems);

internal static partial class AnalysisReportReader
{
    private static readonly (string List, string Property)[] Citations =
    [
        ("causeChain", "evidenceIds"),
        ("impact", "evidenceIds"),
        ("timeline", "evidenceIds"),
        ("findings", "evidenceIds"),
        ("hypotheses", "supportingEvidenceIds"),
        ("hypotheses", "contradictingEvidenceIds"),
        ("correlations", "evidenceIds"),
        ("recommendedActions", "evidenceIds"),
    ];

    // Ids, times and enum values. A mask would make the stored result unreadable.
    private static readonly HashSet<string> FixedFields =
    [
        "schemaVersion", "evidenceNames", "confidenceChanges", "id", "time", "level", "importance", "confidence", "relationship",
        "type", "area", "priority", "relatedHypothesisIds", .. Citations.Select(x => x.Property),
    ];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new UtcTimeConverter() },
    };

    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false };

    private static readonly AnalysisSchema Schema = new(AnalysisPrompt.ResponseSchema);

    public static CheckedReport Read(string text, InvestigationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        try
        {
            using var document = JsonDocument.Parse(text, Strict);
            IReadOnlyList<string> problems = Schema.Check(document.RootElement);
            if (problems.Count > 0)
            {
                return new CheckedReport(null, problems);
            }

            JsonObject answer = JsonObject.Create(document.RootElement)!;
            var names = context.EvidenceIds
                .Select((id, index) => (Id: id, Name: InvestigationContext.NameOf(index)))
                .ToDictionary(x => x.Name, x => x.Id, StringComparer.Ordinal);
            List<string> unknown = ReplaceNames(answer, names);
            AnalysisReport report = answer.Deserialize<AnalysisReport>(Options)! with { EvidenceNames = names };
            problems = [.. unknown, .. References(report), .. Placeholders(report, context)];

            return new CheckedReport(problems.Count == 0 ? report : null, problems);
        }
        // A property name with half of a surrogate pair is an InvalidOperationException.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return new CheckedReport(null, ["$: is not valid JSON"]);
        }
    }

    // The AI repeats text from the telemetry and can write out a secret that an escape hid from the redactor.
    public static string Serialize(AnalysisReport report, SensitiveDataRedactor redactor)
    {
        JsonNode content = JsonSerializer.SerializeToNode(report, Options)!;
        Redact(content, redactor);

        return content.ToJsonString(Options);
    }

    public static AnalysisReport Restore(string content) => JsonSerializer.Deserialize<AnalysisReport>(content, Options)!;

    private static void Redact(JsonNode node, SensitiveDataRedactor redactor)
    {
        if (node is JsonArray items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] is JsonValue value && value.TryGetValue(out string? text))
                {
                    items[i] = redactor.RedactOrMask(text);
                }
                else if (items[i] is { } item)
                {
                    Redact(item, redactor);
                }
            }
        }
        else if (node is JsonObject fields)
        {
            foreach ((string name, JsonNode? field) in fields.ToArray())
            {
                if (FixedFields.Contains(name) || field is null)
                {
                    continue;
                }

                if (field is JsonValue value && value.TryGetValue(out string? text))
                {
                    fields[name] = redactor.RedactOrMask(text);
                }
                else
                {
                    Redact(field, redactor);
                }
            }
        }
    }

    // Puts the ID of the evidence in the place of the name that the model saw.
    private static List<string> ReplaceNames(JsonObject answer, Dictionary<string, Guid> known)
    {
        List<string> problems = [];
        foreach ((string list, string property) in Citations)
        {
            JsonArray entries = answer[list]!.AsArray();
            for (int i = 0; i < entries.Count; i++)
            {
                string[] names = [.. entries[i]![property]!.AsArray().Select(x => x!.GetValue<string>())];
                problems.AddRange(names
                    .Where(x => !known.ContainsKey(x))
                    .Distinct()
                    .Select(x => $"$.{list}[{i}].{property}: cites {x.Trim()}, which is not in the evidence array"));
                entries[i]![property] = new JsonArray([.. names.Select(x => JsonValue.Create(known.GetValueOrDefault(x)))]);
            }
        }

        return problems;
    }

    // The telemetry can contain the same words, and quoting them is correct.
    private static IEnumerable<string> Placeholders(AnalysisReport report, InvestigationContext context) =>
        report.Hypotheses.SelectMany((x, i) => new[] { ("title", x.Title), ("description", x.Description) }
            .Where(y => Placeholder.Matches(y.Item2).Any(z => !context.Json.Contains(z.Value, StringComparison.OrdinalIgnoreCase)))
            .Select(y => $"$.hypotheses[{i}].{y.Item1}: contains a placeholder in brackets instead of a fact"));

    private static IEnumerable<string> References(AnalysisReport report)
    {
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
                yield return $"$.hypotheses[{i}]: cites the same item as supporting and contradicting. Keep it in one list, and leave the hypothesis out if nothing supports it";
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

    [GeneratedRegex(@"\[(component|behaviou?r|mechanism|condition)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder { get; }
}
