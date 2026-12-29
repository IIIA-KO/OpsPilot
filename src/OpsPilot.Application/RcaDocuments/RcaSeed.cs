using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments;

internal sealed partial class RcaSeed
{
    private const string NotDone = "Proposed. Nothing in this list has been done yet.";
    private const int ShortListMaxLength = 4_000;
    private const int ShortTextMaxLength = 250;

    private static readonly (ActionArea? Area, string Title)[] Areas =
    [
        (ActionArea.Guard, "Guards and alerts:"),
        (ActionArea.Data, "Data corrections:"),
        (ActionArea.Code, "Code fixes:"),
        (ActionArea.Configuration, "Configuration changes:"),
        (ActionArea.Process, "Process changes:"),
        (null, "Permanent fixes:"),
    ];

    private readonly RcaCitations _citations;
    private readonly Dictionary<string, string> _hypotheses;
    private readonly SensitiveDataRedactor _redactor;
    private bool _isShort;

    private RcaSeed(AnalysisReport report, IReadOnlyList<EvidenceItem> evidence, SensitiveDataRedactor redactor)
    {
        this._citations = new RcaCitations(report.EvidenceNames, evidence, redactor);
        this._redactor = redactor;
        this._hypotheses = report.Hypotheses.DistinctBy(x => x.Id).ToDictionary(x => x.Id, x => x.Title);
    }

    public static RcaSections From(
        AnalysisDetails result,
        Investigation investigation,
        IReadOnlyList<EvidenceItem> evidence,
        SensitiveDataRedactor redactor,
        DateTimeOffset now
    )
    {
        AnalysisReport report = result.Report;
        RcaDraft draft = result.RcaDraft;
        var seed = new RcaSeed(report, evidence, redactor);

        // The first mention numbers the evidence, and the steps of the chain should count from 1.
        foreach (CauseStep step in report.CauseChain)
        {
            seed._citations.Of(step.EvidenceIds);
        }

        var sections = new RcaSections(
            seed.Section(() => seed.Problem(report, investigation, redactor)),
            seed.Resources(evidence),
            seed.Section(() => seed.CauseChain(report, draft)),
            seed.Section(() => seed.Impact(report)),
            seed.Section(() => seed.Actions(report)),
            seed.Section(() => seed.Remediations(report)),
            string.Empty,
            seed.Section(() => seed.OpenQuestions(draft))
        );

        // Shows all evidence that the other sections name, so it is written after them.
        return sections with { Investigation = seed.Section(() => seed.Log(report, draft, now)) };
    }

    // A long analysis loses the quotes of its evidence first, then the length of its sentences, and entries only at the very end.
    private string Section(Func<string> write)
    {
        this._isShort = false;
        foreach (RcaDetail detail in Enum.GetValues<RcaDetail>())
        {
            this._citations.Detail = detail;
            string text = write();
            if (text.Length <= RcaSections.SectionMaxLength)
            {
                return text;
            }
        }

        this._isShort = true;
        string shortened = write();

        if (shortened.Length <= RcaSections.SectionMaxLength)
        {
            return shortened;
        }

        int end = shortened.LastIndexOf('\n', RcaSections.SectionMaxLength - 1);

        return StorableText.Cut(shortened, end > 0 ? end : RcaSections.SectionMaxLength).TrimEnd();
    }

    private string Problem(AnalysisReport report, Investigation investigation, SensitiveDataRedactor redactor) =>
        report.ProblemStatement is { } statement ? this.Text(statement) : Reported(investigation, redactor);

    private static string Reported(Investigation investigation, SensitiveDataRedactor redactor) =>
        Paragraphs([
            QuoteMark.Replace(redactor.RedactOrMask(investigation.Description ?? investigation.Title), string.Empty),
            investigation.Impact is { } impact ? QuoteMark.Replace(redactor.RedactOrMask(impact), string.Empty) : null,
        ]);

    private string Resources(IReadOnlyList<EvidenceItem> evidence) =>
        this.List(evidence
            .Select(x => (Kind: x.Type switch
            {
                EvidenceType.Log => "Logs",
                EvidenceType.Metric => "Metrics",
                _ => "Data",
            }, x.Source))
            .Distinct()
            .Order()
            .Select(x => $"{x.Kind} from {x.Source}"));

    // "A because B" is only true from the effect to its cause, so the chain starts with the reported problem.
    private string CauseChain(AnalysisReport report, RcaDraft draft)
    {
        LikelyCause? cause = draft.LikelyCause;
        bool leadsToCause = cause is { Confidence: > Rating.Low } && cause.Id == report.Hypotheses[0].Id && report.CauseChain.Count > 1;
        string? events = report.CauseChain.Count == 0
            ? this.Titled("Events in order:", draft.Timeline.Select(x =>
                $"{Time(x.Time)}: {this.Text(x.Description)}{this._citations.InBrackets(x.EvidenceIds)}"))
            : this.Titled(
                leadsToCause ? "Chain of causes, from the problem to the root cause:" : "What the evidence shows so far:",
                report.CauseChain.Select((x, i) => this.Step(x, leadsToCause && i < report.CauseChain.Count - 1)));

        return Paragraphs([
            events,
            this.RootCause(cause),
            report.PlainExplanation is { } explanation ? $"In plain language:\n{this.Text(explanation)}" : null,
        ]);
    }

    private string Step(CauseStep step, bool hasCause)
    {
        string time = this._citations.TimeOf(step.EvidenceIds) is { } at ? $"{Time(at)}: " : string.Empty;
        string statement = this.Text(EndOfClause.Replace(step.Statement, string.Empty));

        return $"{time}{statement}{this._citations.InBrackets(step.EvidenceIds)}{(hasCause ? " because" : ".")}";
    }

    private string RootCause(LikelyCause? cause) => cause switch
    {
        null => "Root cause:\nNot established. The evidence does not show a cause.",
        { Confidence: Rating.Low } => Paragraphs([
            "Root cause:\nNot established. The evidence supports only a hypothesis.",
            $"Hypothesis: {this.Text(cause.Description)}",
            this.Titled("Need to verify:", cause.WouldConfirm.Select(this.Text)),
        ]),
        _ => Paragraphs([
            $"Root cause (likely, {Lower(cause.Confidence)} confidence, not confirmed yet):\n{this.Text(cause.Description)}",
            this.Titled("Need to verify:", cause.WouldConfirm.Select(this.Text)),
        ]),
    };

    private string Impact(AnalysisReport report) =>
        Paragraphs([
            $"Severity: {Lower(report.SeverityAssessment.Level)}. {this.Text(report.SeverityAssessment.Explanation)}",
            this.List(report.Impact.Select(x => this.Text(x.Description) + this._citations.InBrackets(x.EvidenceIds))),
        ]);

    private string Actions(AnalysisReport report)
    {
        string proposed = this.List(report.RecommendedActions
            .Where(x => x.Type == ActionType.Mitigation)
            .OrderByDescending(x => x.Priority)
            .Select(this.Action));

        return proposed.Length == 0 ? string.Empty : Paragraphs([NotDone, proposed]);
    }

    private string Remediations(AnalysisReport report)
    {
        RecommendedAction[] fixes = [.. report.RecommendedActions.Where(x => x.Type == ActionType.Prevention)];
        if (fixes.Length == 0)
        {
            return string.Empty;
        }

        IEnumerable<string?> groups = Areas.Select(x => this.Titled(x.Title, fixes.Where(y => y.Area == x.Area).Select(this.Action)));
        // The AI lists them in the order in which they should go live.
        IEnumerable<string> steps = fixes.Select((x, i) =>
            string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {this.Text(x.Title)}"));

        return Paragraphs([
            NotDone,
            .. groups,
            fixes.Length > 1 ? $"Deployment sequence:\n{string.Join('\n', steps)}" : null,
        ]);
    }

    private string Log(AnalysisReport report, RcaDraft draft, DateTimeOffset now)
    {
        this._citations.ShowAgain();
        List<string?> parts = [string.Create(CultureInfo.InvariantCulture, $"{now.UtcDateTime:yyyy-MM-dd}, analysis of the collected evidence")];
        // An older result has no chain, and its findings are the closest thing to one.
        IEnumerable<(string Text, IReadOnlyList<Guid> Evidence)> steps = report.CauseChain.Count > 0
            ? report.CauseChain.Select(x => (x.Explanation, x.EvidenceIds))
            : draft.Findings.Select(x => (x.Description, x.EvidenceIds));
        foreach ((string text, IReadOnlyList<Guid> evidence) in steps)
        {
            parts.Add(this.Text(text));
            parts.Add(this._citations.Blocks(evidence));
        }

        if (draft.LikelyCause is { } cause)
        {
            parts.Add($"Assessment of the likely cause:\n{this.Text(cause.Reasoning)}");
            if (cause.ContradictingEvidenceIds.Count > 0)
            {
                parts.Add("Evidence that speaks against it:");
                parts.Add(this._citations.Blocks(cause.ContradictingEvidenceIds));
            }

            parts.Add(this.Titled("Would rule it out:", cause.WouldDisprove.Select(this.Text)));
        }

        parts.AddRange(draft.OtherPossibleCauses.Select(x => Paragraphs([
            $"Hypothesis: {this.Text(x.Description)} Confidence: {Lower(x.Confidence)}.{this._citations.InBrackets(x.SupportingEvidenceIds)}",
            this.Titled("Need to verify:", x.WouldConfirm.Select(this.Text)),
        ])));
        parts.Add(this.Titled("Next checks:", draft.NextSteps.Select(this.Action)));
        if (this._citations.RemainingBlocks() is { Length: > 0 } others)
        {
            parts.Add("Other evidence named in this document:");
            parts.Add(others);
        }

        return Paragraphs(parts);
    }

    private string OpenQuestions(RcaDraft draft) =>
        Paragraphs([
            this.List(draft.OpenQuestions.Select(x =>
                $"{this.Text(x.Description)} Why it matters: {this.Text(x.WhyItMatters)} Where to look: {this.Text(x.SuggestedSource)}")),
            this.Titled("Limits of this analysis:", draft.Limitations.Select(this.Text)),
        ]);

    private string Action(RecommendedAction action) =>
        $"{this.Text(action.Title)}: {this.Text(action.Description)} Success criterion: {this.Text(action.Validation)}{this._citations.InBrackets(action.EvidenceIds)}";

    private string Text(string text)
    {
        string line = HypothesisId.Replace(this.Plain(text), x =>
            this._hypotheses.TryGetValue(x.Groups[1].Value, out string? title) ? $"the hypothesis '{this.Plain(title)}'" : x.Value);
        if (this._isShort && line.Length > ShortTextMaxLength)
        {
            line = line[..Math.Max(line.LastIndexOf(' ', ShortTextMaxLength), 1)] + "…";
        }

        return this._citations.Expand(line);
    }

    private string? Titled(string title, IEnumerable<string> items) =>
        this.List(items) is { Length: > 0 } list ? $"{title}\n{list}" : null;

    private static string Paragraphs(IEnumerable<string?> parts) =>
        string.Join("\n\n", parts.Where(x => !string.IsNullOrWhiteSpace(x))).ReplaceLineEndings("\n").Trim();

    private static string Time(DateTimeOffset time) =>
        string.Create(CultureInfo.InvariantCulture, $"{time.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC");

    private string List(IEnumerable<string> items)
    {
        var list = new StringBuilder();
        int left = 0;
        foreach (string item in items)
        {
            if (left > 0 || this._isShort && list.Length + item.Length > ShortListMaxLength)
            {
                left++;
            }
            else
            {
                list.Append("- ").Append(item).Append('\n');
            }
        }

        if (left > 0)
        {
            list.Append(CultureInfo.InvariantCulture, $"- {left} more entries were left out to keep this section short");
        }

        return list.ToString().Trim();
    }

    // The start and the end of a line are its format in the document, so text of the AI must not look like evidence or a heading.
    private string Plain(string text)
    {
        string line = LineMark.Replace(OneLine(this._redactor.RedactOrMask(text)), string.Empty);
        line = EvidenceNumber.Replace(line, "evidence item ");
        if (DateLine.IsMatch(line))
        {
            return $"On {line}";
        }

        return line.EndsWith(':') ? $"{line[..^1]}." : line;
    }

    private static string OneLine(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Lower<TLevel>(TLevel level)
        where TLevel : struct, Enum => level.ToString().ToLowerInvariant();

    [GeneratedRegex(@"(?:[\s.,;:]|\bbecause\b)+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EndOfClause { get; }

    [GeneratedRegex(@"\b(?:the )?(?:hypothesis )?(hypothesis-\d{1,3})\b", RegexOptions.CultureInvariant)]
    private static partial Regex HypothesisId { get; }

    [GeneratedRegex(@"^(?:(?:>|-|\d+[.)])\s+)+", RegexOptions.CultureInvariant)]
    private static partial Regex LineMark { get; }

    [GeneratedRegex(@"^[ \t]*>[> \t]*", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex QuoteMark { get; }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}(?:,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex DateLine { get; }

    [GeneratedRegex(@"\bEvidence (?=\d)", RegexOptions.CultureInvariant)]
    private static partial Regex EvidenceNumber { get; }
}
