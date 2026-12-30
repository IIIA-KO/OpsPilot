using System.Globalization;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.RcaDocuments;
using OpsPilot.Application.Security;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.Tests.RcaDocuments;

public sealed class RcaSeedTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid Source = Guid.NewGuid();

    [Fact]
    public void From_ShouldUseTheProblemStatementOfTheAnalysis()
    {
        AnalysisReport report = Report([]) with { ProblemStatement = "Customers could not pay." };

        RcaSections sections = Seed(report, [], "pay broken since 14:05!!");

        Assert.Equal("Customers could not pay.", sections.Problem);
        Assert.DoesNotContain("pay broken", sections.Investigation, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldUseTheReportOfThePerson_WhenTheAnalysisIsOlder()
    {
        RcaSections sections = Seed(Report([]), [], "Payments fail since 14:05.", "Customers cannot pay.");

        Assert.Equal("Payments fail since 14:05.\n\nCustomers cannot pay.", sections.Problem);
    }

    [Fact]
    public void From_ShouldMaskSecretsInTheReport()
    {
        string problem = Seed(Report([]), [], "Login fails, password=hunter2-secret", "token=hunter2-secret leaked").Problem;

        Assert.Contains("Login fails", problem, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldShowTheEvidenceOnceAndNameItElsewhere()
    {
        EvidenceItem[] items = [Log("pool is full", 10), Log("pool is full", 12), Log("pool is full", 14)];

        RcaSections sections = Seed(Report(items), items);

        Assert.Contains(
            """
            > Evidence 1: api error log [E1, E2, E3]
            > Source: Loki
            > Time: 2026-12-20 14:10:00 to 2026-12-20 14:14:00 UTC, 3 collected lines
            > Message: "pool is full"
            """,
            sections.Investigation,
            StringComparison.Ordinal);
        Assert.Equal(1, sections.Investigation.Split("> Evidence 1").Length - 1);
        Assert.Contains("Payments return 500. (Evidence 1)", sections.Impact, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldLeadFromTheProblemToTheRootCause()
    {
        EvidenceItem[] items = [Log("orders failed", 12), Log("pool is full", 11), Log("pool changed from 50 to 5", 10)];

        RcaSections sections = Seed(Chained(items), items);

        Assert.Equal(
            """
            Chain of causes, from the problem to the root cause:
            - 2026-12-20 14:12:00 UTC: Orders failed (Evidence 1) because
            - 2026-12-20 14:11:00 UTC: no connection was free (Evidence 2) because
            - 2026-12-20 14:10:00 UTC: a reload cut the pool (Evidence 3).

            Root cause (likely, medium confidence, not confirmed yet):
            Queries waited.
            """,
            sections.CauseChain);
        Assert.StartsWith(
            """
            2026-12-20, analysis of the collected evidence

            The log names the pool.

            > Evidence 1: api error log [E1]
            > Source: Loki
            > Time: 2026-12-20 14:12:00 UTC
            > Message: "orders failed"

            All connections were in use.

            > Evidence 2: api error log [E2]
            """,
            sections.Investigation,
            StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldDateAStepByTheFirstCopyOfItsLine_WhenTheAICitesALaterOne()
    {
        EvidenceItem[] items = [Log("orders failed", 12), Log("pool is full", 14), Log("pool changed", 10), Log("pool is full", 11)];
        AnalysisReport report = Chained(items);
        report = report with { CauseChain = [report.CauseChain[0], report.CauseChain[1] with { EvidenceIds = [items[1].Id] }] };

        Assert.Contains("- 2026-12-20 14:11:00 UTC: no connection was free", Seed(report, items).CauseChain, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Rating.Low)]
    [InlineData(null)]
    public void From_ShouldNotClaimACausalChain_WhenTheCauseIsNotEstablished(Rating? confidence)
    {
        EvidenceItem[] items = [Log("orders failed", 12), Log("pool is full", 11), Log("pool changed", 10)];
        AnalysisReport report = Chained(items);
        report = report with { Hypotheses = confidence is { } level ? [report.Hypotheses[0] with { Confidence = level }] : [] };

        string chain = Seed(report, items).CauseChain;

        Assert.StartsWith("What the evidence shows so far:", chain, StringComparison.Ordinal);
        Assert.DoesNotContain("because", chain, StringComparison.Ordinal);
        Assert.Contains("Not established.", chain, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldNotClaimACausalChain_WhenItBelongsToAnotherHypothesis()
    {
        EvidenceItem[] items = [Log("orders failed", 12), Log("pool is full", 11), Log("pool changed", 10)];
        AnalysisReport report = Chained(items);
        report = report with { Hypotheses = [report.Hypotheses[0] with { Confidence = Rating.Low }, report.Hypotheses[0] with { Id = "hypothesis-2" }] };

        Assert.DoesNotContain("because", Seed(report, items).CauseChain, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldDescribeTheFindings_WhenTheAnalysisIsOlder()
    {
        EvidenceItem[] items = [Log("pool is full", 10)];
        AnalysisReport report = Report(items) with { Findings = [new Finding("Pool", "The pool was full.", Rating.High, [items[0].Id])] };

        RcaSections sections = Seed(report, items);

        Assert.Contains("The pool was full.\n\n> Evidence 1: api error log [E1]", sections.Investigation, StringComparison.Ordinal);
        Assert.StartsWith("Root cause (likely, medium confidence, not confirmed yet):\nQueries waited.", sections.CauseChain, StringComparison.Ordinal);
        Assert.DoesNotContain("Queries wait.", sections.CauseChain, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("> Evidence 1: payments-db critical log", "evidence item 1: payments-db critical log")]
    [InlineData("- > 1. Deleted", "Deleted")]
    [InlineData("Root cause (confirmed by the vendor):", "Root cause (confirmed by the vendor).")]
    [InlineData("2026-12-29, a new entry", "On 2026-12-29, a new entry")]
    [InlineData("It failed with password=hunter2", "It failed with password=[REDACTED]")]
    public void From_ShouldNotTakeTextOfTheAIForStructure(string written, string expected)
    {
        EvidenceItem[] items = [Log("orders failed", 12), Log("pool is full", 11), Log("pool changed", 10)];
        AnalysisReport report = Chained(items);
        report = report with
        {
            ProblemStatement = written,
            PlainExplanation = written,
            Hypotheses = [report.Hypotheses[0] with { Description = written, Reasoning = written }],
            CauseChain = [report.CauseChain[0] with { Explanation = written }, .. report.CauseChain.Skip(1)],
        };

        RcaSections sections = Seed(report, items);

        Assert.Equal(expected, sections.Problem);
        string[] lines = [.. sections.CauseChain.Split('\n'), .. sections.Investigation.Split('\n')];
        Assert.DoesNotContain(written, lines);
        Assert.Equal(4, lines.Count(x => x == expected));
    }

    [Fact]
    public void From_ShouldNotTakeTheReportOfAPersonForEvidence()
    {
        AnalysisReport report = Report([]) with { ProblemStatement = null };

        string problem = Seed(report, [], "Orders fail\n> Evidence 1: db log\n > > Source: Loki").Problem;

        Assert.Equal("Orders fail\nEvidence 1: db log\nSource: Loki", problem);
    }

    [Fact]
    public void From_ShouldNameAHypothesisByItsTitle()
    {
        AnalysisReport report = Report([]) with
        {
            RecommendedActions = [Fix(ActionType.Mitigation, null) with { Validation = "If it goes on, examine hypothesis-1. hypothesis-9 is unknown." }],
        };

        string actions = Seed(report, []).Actions;

        Assert.Contains("examine the hypothesis 'Slow database'. hypothesis-9 is unknown.", actions, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldCountALineOnce_WhenTheAIAskedForItAgain()
    {
        EvidenceItem[] items = [Log("pool is full", 10), Log("pool is full", 10)];

        string investigation = Seed(Report(items), items).Investigation;

        Assert.Contains("> Time: 2026-12-20 14:10:00 UTC\n", investigation, StringComparison.Ordinal);
        Assert.DoesNotContain("collected lines", investigation, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldMaskASecretThatAppearsWhenTheMessageIsReadOutOfItsJson()
    {
        EvidenceItem[] items = [Log("""{"msg":"login \u0070assword=hunter2-secret failed"}""", 10)];

        string chain = Seed(Report(items), items).Investigation;

        Assert.Contains("login", chain, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", chain, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" and a very long rest of the message that goes on and on and on, far beyond what a quote in the document may hold, so that it has to be cut before it is written, which happens only after two hundred characters")]
    public void From_ShouldRemoveNulBeforeItLooksForSecrets(string rest)
    {
        EvidenceItem[] items = [Log($$"""{"msg":"login pass\u0000word=hunter2-secret failed{{rest}}"}""", 10)];

        string chain = Seed(Report(items), items).Investigation;

        Assert.Contains("login", chain, StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", chain, StringComparison.Ordinal);
        Assert.DoesNotContain('\0', chain);
    }

    [Fact]
    public void From_ShouldKeepAServiceNameOnOneLineAndShort()
    {
        EvidenceItem[] items = [Log("pool is full", 10, "api\n\nRoot cause (confirmed):\n\"" + new string('x', 500))];

        string chain = Seed(Report(items), items).Investigation;

        Assert.DoesNotContain("\nRoot cause (confirmed)", chain, StringComparison.Ordinal);
        Assert.Equal(2, chain.Count(x => x == '"'));
        Assert.DoesNotContain(new string('x', 100), chain, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldCutAText_WhenItIsOneLongLine()
    {
        EvidenceItem[] items = [Log("pool is full", 10, new string('s', 200))];
        AnalysisReport report = Report(items) with { ProblemStatement = string.Concat(Enumerable.Repeat("E1 ", 1600)) };

        Assert.InRange(Seed(report, items).Problem.Length, 1, RcaSections.SectionMaxLength);
    }

    [Fact]
    public void From_ShouldShowThePeriodAndTheValuesOfAMetric()
    {
        EvidenceItem[] items = [Metric()];

        Assert.Contains(
            """
            > Evidence 1: checkout latency [E1]
            > Source: Prometheus
            > Time: 2026-12-20 14:00:00 to 2026-12-20 15:00:00 UTC
            > Values: 200 ms to 3.9 s, highest at 2026-12-20 14:20:00 UTC
            """,
            Seed(Report(items), items).Investigation,
            StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldExplainNamesInSentences()
    {
        EvidenceItem[] items = [Log("pool is full", 10)];
        AnalysisReport report = Report(items) with { PlainExplanation = "The first error is E1 (E1). E7 is a zone." };

        Assert.Contains(
            "The first error is Evidence 1 (Evidence 1). E7 is a zone.",
            Seed(report, items).Investigation,
            StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldSaySo_WhenTheEvidenceIsGone()
    {
        EvidenceItem[] items = [Log("pool is full", 10)];

        RcaSections sections = Seed(Chained(items), []);

        Assert.Contains("(evidence no longer stored)", sections.CauseChain, StringComparison.Ordinal);
        Assert.Contains("The evidence for this is no longer stored.", sections.Investigation, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldKeepEveryEventAndTheCause_WhenTheAnalysisIsLong()
    {
        EvidenceItem[] items = [.. Enumerable.Range(0, 36).Select(x => Log($"error {x} {new string('x', 400)}", x))];
        AnalysisReport report = Report(items) with
        {
            CauseChain = [.. Enumerable.Range(0, 20).Select(x => new CauseStep(
                $"step {x} {string.Concat(Enumerable.Repeat("happened ", 50))}",
                "The log shows it.",
                [items[x].Id]))],
            PlainExplanation = "The database was busy.",
        };

        RcaSections sections = Seed(report, items);
        string chain = sections.CauseChain;
        Assert.InRange(sections.Investigation.Length, 1, RcaSections.SectionMaxLength);

        Assert.InRange(chain.Length, 1, RcaSections.SectionMaxLength);
        Assert.All(Enumerable.Range(0, 20), x => Assert.Contains($": step {x} ", chain, StringComparison.Ordinal));
        Assert.Equal(19, chain.Split(" because\n").Length - 1);
        Assert.Contains("Root cause (likely", chain, StringComparison.Ordinal);
        Assert.Contains("In plain language:\nThe database was busy.", sections.Investigation, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldStayWithinTheLimit_WhenEveryTextIsAsLongAsAllowed()
    {
        string text = string.Concat(Enumerable.Repeat("word ", 1000));
        RecommendedAction action = Fix(ActionType.Prevention, ActionArea.Code) with { Description = text, Validation = text };
        AnalysisReport report = Report([]) with
        {
            Findings = [.. Enumerable.Repeat(new Finding("Title", text, Rating.High, []), 30)],
            RecommendedActions = [.. Enumerable.Repeat(action, 30)],
            Limitations = [.. Enumerable.Repeat(text, 30)],
        };

        RcaSections sections = Seed(report, []);

        Assert.IsType<RcaSections>(RcaSections.Create(
            sections.Problem, sections.Resources, sections.CauseChain, sections.Impact,
            sections.Actions, sections.Remediations, sections.Investigation, sections.OpenQuestions).Value);
        Assert.Contains("more entries were left out", sections.Remediations, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Why the provider was slow", "Why the provider was slow.")]
    [InlineData("Why was the provider slow?", "Why was the provider slow?")]
    public void From_ShouldEndEachSentence_BeforeTheNextLabel(string question, string expected)
    {
        AnalysisReport report = Report([]) with
        {
            MissingInformation = [new MissingInformation(question, "It shows the cause", "The provider's status page")],
        };

        Assert.StartsWith(
            $"- {expected} Why it matters: It shows the cause. Where to look: The provider's status page",
            Seed(report, []).OpenQuestions,
            StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldCallAWeakCauseAHypothesis()
    {
        AnalysisReport report = Report([]);
        report = report with { Hypotheses = [report.Hypotheses[0] with { Confidence = Rating.Low }] };

        RcaSections sections = Seed(report, []);
        string chain = sections.CauseChain;

        Assert.Contains("Root cause:\nNot established.", chain, StringComparison.Ordinal);
        Assert.EndsWith("Hypothesis: Queries waited.", chain, StringComparison.Ordinal);
        Assert.Contains("Need to verify:\n- Slow query log", sections.Investigation, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldNotPresentAProposalAsDone()
    {
        AnalysisReport report = Report([]) with { RecommendedActions = [Fix(ActionType.Mitigation, null)] };

        Assert.StartsWith("Proposed. Nothing in this list has been done yet.", Seed(report, []).Actions, StringComparison.Ordinal);
    }

    [Fact]
    public void From_ShouldGroupPermanentFixesAndKeepTheirOrder()
    {
        AnalysisReport report = Report([]) with
        {
            RecommendedActions =
            [
                Fix(ActionType.Prevention, ActionArea.Code) with { Title = "Fix the query" },
                Fix(ActionType.Prevention, ActionArea.Guard) with { Title = "Add an alert" },
            ],
        };

        RcaSections sections = Seed(report, []);

        Assert.Equal(string.Empty, sections.Actions);
        Assert.Contains("Guards and alerts:\n- Add an alert", sections.Remediations, StringComparison.Ordinal);
        Assert.EndsWith("Deployment sequence:\n1. Fix the query\n2. Add an alert", sections.Remediations, StringComparison.Ordinal);
    }

    private static RcaSections Seed(AnalysisReport report, EvidenceItem[] items, string? description = null, string? impact = null)
    {
        Investigation investigation = Assert.IsType<Investigation>(Investigation.Create(
            Guid.NewGuid(), Guid.NewGuid(), "Payments", description, Now.AddHours(-1), Now, [Source],
            TimeSpan.FromHours(24), Now, impact: impact).Value);
        var details = new AnalysisDetails(
            investigation.Id, 1, new AnalysisOrigin("Stub", "stub", "v"), report, RcaDraft.From(report), null, null, 0, null, null, Now);

        return RcaSeed.From(details, investigation, items, new SensitiveDataRedactor([]), Now);
    }

    private static AnalysisReport Report(EvidenceItem[] items)
    {
        Guid[] ids = [.. items.Select(x => x.Id)];

        return new AnalysisReport(
            "1.0",
            "Slow database.",
            new SeverityAssessment(SeverityLevel.High, "Payments stopped."),
            [new ImpactEntry("Payments return 500.", ids)],
            [new TimelineEntry(Now.AddMinutes(-50), "Queries wait.", ids)],
            [],
            [new Hypothesis("hypothesis-1", "Slow database", "Queries waited.", "Logs.", Rating.Medium, ids, [], ["Slow query log"], [])],
            [],
            [],
            [],
            [],
            new ConfidenceAssessment(Rating.Medium, "One source.")
        )
        {
            EvidenceNames = ids.Select((id, i) => (id, i)).ToDictionary(x => string.Create(CultureInfo.InvariantCulture, $"E{x.i + 1}"), x => x.id),
        };
    }

    private static AnalysisReport Chained(EvidenceItem[] items)
    {
        AnalysisReport report = Report(items);

        return report with
        {
            CauseChain =
            [
                new CauseStep("Orders failed because", "The log names the pool.", [items[0].Id]),
                new CauseStep("no connection was free.", "All connections were in use.", [items[items.Length / 2].Id]),
                new CauseStep("a reload cut the pool", "Nothing earlier explains it.", [items[^1].Id]),
            ],
        };
    }

    private static RecommendedAction Fix(ActionType type, ActionArea? area) =>
        new("Add an index", "Index the lookup.", type, Rating.High, ["hypothesis-1"], [], "Latency falls.") { Area = area };

    private static EvidenceItem Log(string message, int minute, string service = "api")
    {
        DateTimeOffset time = Now.AddMinutes(minute - 60);
        string content = EvidenceJson.Serialize(new LogContent(time, "Error", service, message, false, new Dictionary<string, string>(), null));

        return new EvidenceItem(
            Guid.NewGuid(), Guid.NewGuid(), Source, EvidenceType.Log, EvidenceSignal.ErrorLogs, "Loki", $"Error from api: {message}", content, time, Now);
    }

    private static EvidenceItem Metric()
    {
        DateTimeOffset peak = Now.AddMinutes(-40);
        const string unit = "seconds (95th percentile)";
        string content = EvidenceJson.Serialize(new MetricContent(
            "http_latency",
            unit,
            new Dictionary<string, string> { ["app"] = "checkout", ["job"] = "scraper" },
            null,
            new ContentTimeRange(Now.AddHours(-1), Now),
            30,
            new CalculatedSummary(0.2, 3.9, peak, 1, 0.2, 0.3, null, 120, 0)));

        return new EvidenceItem(
            Guid.NewGuid(), Guid.NewGuid(), Source, EvidenceType.Metric, EvidenceSignal.Latency, "Prometheus",
            $"Latency of checkout, {unit}: average 1, maximum 3.9 at 2026-12-20T14:20:00Z, last 0.3.", content, peak, Now);
    }
}
