using System.Text.Json;
using System.Text.Json.Nodes;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Security;

namespace OpsPilot.Application.Tests.Analysis;

public sealed class AnalysisReportReaderTests
{
    private static readonly Guid First = Guid.Parse("00000000-0000-7000-9000-000000000001");
    private static readonly Guid Second = Guid.Parse("00000000-0000-7000-9000-000000000002");

    [Fact]
    public void Read_ShouldReturnReportThatSurvivesStorage()
    {
        CheckedReport read = Read(Valid());

        AnalysisReport report = Assert.IsType<AnalysisReport>(read.Report);
        Assert.Empty(read.Problems);
        Assert.Equal(CorrelationKind.TemporalCorrelation, Assert.Single(report.Correlations).Relationship);
        string stored = AnalysisReportReader.Serialize(report, NoPatterns);
        Assert.Equal(stored, AnalysisReportReader.Serialize(AnalysisReportReader.Restore(stored), NoPatterns));
        Assert.True(JsonElement.DeepEquals(
            JsonElement.Parse(stored.Replace("\\u002B00:00", "Z", StringComparison.Ordinal)),
            JsonElement.Parse(Stored(Valid()).ToJsonString())
        ));
    }

    [Theory]
    [InlineData("causeChain", "evidenceIds")]
    [InlineData("impact", "evidenceIds")]
    [InlineData("timeline", "evidenceIds")]
    [InlineData("findings", "evidenceIds")]
    [InlineData("hypotheses", "supportingEvidenceIds")]
    [InlineData("hypotheses", "contradictingEvidenceIds")]
    [InlineData("correlations", "evidenceIds")]
    [InlineData("recommendedActions", "evidenceIds")]
    public void Read_ShouldRejectEvidenceThatWasNotSent(string list, string property)
    {
        JsonObject report = Valid();
        report[list]![0]![property] = new JsonArray(property.StartsWith("contradicting", StringComparison.Ordinal) ? "E2" : "E1", "E3");

        AssertRejected(report, $"$.{list}[0].{property}: cites E3, which is not in the evidence array");
    }

    [Theory]
    [InlineData("00000000-0000-7000-9000-000000000001")]
    [InlineData("e1")]
    [InlineData("E12345")]
    [InlineData("sentinel")]
    public void Read_ShouldRejectAnythingButAShortEvidenceName(string name)
    {
        JsonObject report = Valid();
        report["findings"]![0]!["evidenceIds"] = new JsonArray(name);

        AssertRejected(report, "$.findings[0].evidenceIds[0]: must match");
        Assert.DoesNotContain(name, Assert.Single(Read(report).Problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("title", "[Component] is slow")]
    [InlineData("description", "orders-api fails because [mechanism]")]
    public void Read_ShouldRejectPlaceholderInsteadOfAFact(string property, string text)
    {
        JsonObject report = Valid();
        report["hypotheses"]![0]![property] = text;

        AssertRejected(report, $"$.hypotheses[0].{property}: contains a placeholder");
    }

    [Fact]
    public void Read_ShouldAcceptPlaceholderText_WhenTheEvidenceContainsIt()
    {
        JsonObject report = Valid();
        report["hypotheses"]![0]!["description"] = "The query fails on the column [Condition].";

        Assert.NotNull(Read(report, """{"message":"Invalid column [condition]"}""").Report);
    }

    [Fact]
    public void Read_ShouldRejectConfidenceChangesOfTheModel()
    {
        AssertRejected(WithNoChanges(Valid()), "$: has a property that the schema does not define");
    }

    [Fact]
    public void Read_ShouldNotVisitTheItemsOfAListThatIsTooLong()
    {
        JsonObject report = Valid();
        report["recommendedActions"] = new JsonArray([.. Enumerable.Range(0, 5000).Select(_ => new JsonObject())]);

        Assert.StartsWith("$.recommendedActions: allows at most", Assert.Single(Read(report).Problems), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_ShouldRejectHypothesisIdThatEndsWithALineBreak()
    {
        JsonObject report = Valid();
        report["hypotheses"]![0]!["id"] = "hypothesis-1\n";

        AssertRejected(report, "$.hypotheses[0].id: must match");
    }

    [Fact]
    public void Read_ShouldAcceptOtherTextInBrackets()
    {
        JsonObject report = Valid();
        report["hypotheses"]![0]!["description"] = "The log says [error] for items[0].";

        Assert.NotNull(Read(report).Report);
    }

    [Theory]
    [InlineData("impact")]
    [InlineData("timeline")]
    [InlineData("findings")]
    public void Read_ShouldRejectClaimWithoutEvidence(string list)
    {
        JsonObject report = Valid();
        report[list]![0]!["evidenceIds"] = new JsonArray();

        AssertRejected(report, $"$.{list}[0].evidenceIds");
    }

    [Fact]
    public void Read_ShouldRejectHypothesisWithoutSupportOrWaysToTestIt()
    {
        JsonObject report = Valid();
        JsonNode hypothesis = report["hypotheses"]![0]!;
        hypothesis["supportingEvidenceIds"] = new JsonArray();
        hypothesis["wouldConfirm"] = new JsonArray();
        hypothesis["wouldDisprove"] = new JsonArray();

        AssertRejected(
            report,
            "$.hypotheses[0].supportingEvidenceIds",
            "$.hypotheses[0].wouldConfirm",
            "$.hypotheses[0].wouldDisprove"
        );
    }

    [Fact]
    public void Read_ShouldRejectCorrelationOfOneItemWithItself()
    {
        JsonObject report = Valid();
        report["correlations"]![0]!["evidenceIds"] = new JsonArray("E1", "E1");

        AssertRejected(report, "$.correlations[0].evidenceIds: needs at least 2 different items");
    }

    [Fact]
    public void Read_ShouldRejectAnOverlongHypothesisId()
    {
        JsonObject report = Valid();
        report["hypotheses"]![0]!["id"] = $"hypothesis-{new string('1', 1000)}";

        Assert.Null(Read(report).Report);
    }

    [Fact]
    public void Read_ShouldRejectContradictingReferences()
    {
        JsonObject report = Valid();
        report["hypotheses"]![0]!["contradictingEvidenceIds"] = new JsonArray("E1");
        report["hypotheses"]!.AsArray().Add(report["hypotheses"]![0]!.DeepClone());
        report["recommendedActions"]![0]!["relatedHypothesisIds"] = new JsonArray("hypothesis-9");

        AssertRejected(
            report,
            "$.hypotheses[0]: cites the same item as supporting and contradicting. Keep it in one list, and leave the hypothesis out if nothing supports it",
            "$.hypotheses[1]: cites the same item as supporting and contradicting. Keep it in one list, and leave the hypothesis out if nothing supports it",
            "$.hypotheses: two hypotheses have the same id",
            "$.recommendedActions[0].relatedHypothesisIds: names a hypothesis that does not exist"
        );
    }

    [Theory]
    [InlineData("summary", "\"\"")]
    [InlineData("summary", "null")]
    [InlineData("summary", "5")]
    [InlineData("schemaVersion", "\"2.0\"")]
    [InlineData("limitations", "[null]")]
    [InlineData("severityAssessment", """{"level":"Fatal","explanation":"x"}""")]
    [InlineData("severityAssessment", """{"level":"Low"}""")]
    [InlineData("sentinel-extra", "1")]
    public void Read_ShouldRejectAnswerThatBreaksTheSchemaWithoutRepeatingItsText(string property, string value)
    {
        JsonObject report = Valid();
        report[property] = JsonNode.Parse(value);

        CheckedReport read = Read(report);

        Assert.Null(read.Report);
        Assert.NotEmpty(read.Problems);
        Assert.DoesNotContain(read.Problems, x => x.Contains("sentinel", StringComparison.Ordinal) || x.Contains("Fatal", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("I think the database was slow.")]
    [InlineData("```json\n{}\n```")]
    [InlineData("""{"summary":"a","summary":"b"}""")]
    [InlineData("[]")]
    [InlineData("""{"\ud800":1}""")]
    public void Read_ShouldRejectTextThatIsNotOneJsonObject(string text)
    {
        CheckedReport read = AnalysisReportReader.Read(text, Context("{}", First));

        Assert.Null(read.Report);
        Assert.NotEmpty(read.Problems);
    }

    [Fact]
    public void Draft_ShouldRankCausesAndSeparateFixesFromChecks()
    {
        JsonObject report = Valid();
        JsonArray hypotheses = report["hypotheses"]!.AsArray();
        hypotheses.Add(Changed(hypotheses[0]!, ("id", "hypothesis-2"), ("title", "Strong cause"), ("confidence", "High")));
        JsonArray actions = report["recommendedActions"]!.AsArray();
        actions.Add(Changed(actions[0]!, ("title", "Read slow query log"), ("type", "Diagnostic")));

        var draft = RcaDraft.From(Read(report).Report!);

        Assert.Equal("Strong cause", draft.LikelyCause?.Title);
        Assert.Equal(["Slow database"], draft.OtherPossibleCauses.Select(x => x.Title));
        Assert.Equal(["Add an index"], draft.ProposedFixes.Select(x => x.Title));
        Assert.Equal(["Read slow query log"], draft.NextSteps.Select(x => x.Title));
        Assert.Contains("not confirmed", draft.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public void Draft_ShouldNameNoCause_WhenThereIsNoHypothesis()
    {
        JsonObject report = Valid();
        report["hypotheses"] = new JsonArray();
        report["recommendedActions"] = new JsonArray();

        Assert.Null(RcaDraft.From(Read(report).Report!).LikelyCause);
    }

    private static JsonNode Changed(JsonNode node, params (string Name, string Value)[] changes)
    {
        JsonNode copy = node.DeepClone();
        foreach ((string name, string value) in changes)
        {
            copy[name] = value;
        }

        return copy;
    }

    private static JsonObject Stored(JsonObject report)
    {
        string json = report.ToJsonString()
            .Replace("\"E1\"", $"\"{First}\"", StringComparison.Ordinal)
            .Replace("\"E2\"", $"\"{Second}\"", StringComparison.Ordinal);
        JsonObject stored = WithNoChanges(JsonNode.Parse(json)!.AsObject());
        stored["evidenceNames"] = new JsonObject { ["E1"] = First.ToString(), ["E2"] = Second.ToString() };

        return stored;
    }

    private static readonly SensitiveDataRedactor NoPatterns = new([]);

    [Fact]
    public void Serialize_ShouldMaskSecretsThatTheAIWrote()
    {
        JsonObject answer = Valid();
        answer["summary"] = "The log says password=hunter2.";
        answer["causeChain"]![0]!["explanation"] = "It shows token=hunter2.";
        answer["hypotheses"]![0]!["wouldConfirm"]![0] = "Sign in with password=hunter2";

        string stored = AnalysisReportReader.Serialize(Assert.IsType<AnalysisReport>(Read(answer).Report), NoPatterns);

        Assert.DoesNotContain("hunter2", stored, StringComparison.Ordinal);
        Assert.Contains("password=[REDACTED]", AnalysisReportReader.Restore(stored).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Serialize_ShouldKeepIdsAndRatings_WhenAPatternOfTheOperatorMatchesThem()
    {
        AnalysisReport report = Assert.IsType<AnalysisReport>(Read(Valid()).Report);

        AnalysisReport stored = AnalysisReportReader.Restore(AnalysisReportReader.Serialize(report, new SensitiveDataRedactor(["[A-Za-z0-9-]+"])));

        Assert.Equal(report.Hypotheses[0].SupportingEvidenceIds, stored.Hypotheses[0].SupportingEvidenceIds);
        Assert.Equal(report.RecommendedActions[0].RelatedHypothesisIds, stored.RecommendedActions[0].RelatedHypothesisIds);
        Assert.Equal(report.Timeline[0].Time, stored.Timeline[0].Time);
        Assert.DoesNotContain("slow", stored.Summary, StringComparison.Ordinal);
    }

    private static JsonObject WithNoChanges(JsonObject report)
    {
        report["confidenceChanges"] = new JsonArray();

        return report;
    }

    private static InvestigationContext Context(string json, params Guid[] evidenceIds) =>
        new(json, evidenceIds, evidenceIds.Length, new HashSet<Guid>(), false);

    private static CheckedReport Read(JsonObject report, string context = "{}") =>
        AnalysisReportReader.Read(report.ToJsonString(), Context(context, First, Second));

    private static void AssertRejected(JsonObject report, params string[] problems)
    {
        CheckedReport read = Read(report);

        Assert.Null(read.Report);
        Assert.Equal(problems.Length, read.Problems.Count);
        Assert.All(problems, x => Assert.Contains(read.Problems, y => y.StartsWith(x, StringComparison.Ordinal)));
    }

    private static JsonObject Valid() => JsonNode.Parse("""
        {"schemaVersion":"1.2","summary":"The API was slow.","problemStatement":"Users waited.","plainExplanation":"The database was slow.","causeChain":[{"statement":"Users waited","explanation":"The log shows it.","evidenceIds":["E1"]}],"severityAssessment":{"level":"Medium","explanation":"Some requests."},
        "impact":[{"description":"Slow requests.","evidenceIds":["E1"]}],
        "timeline":[{"time":"2026-12-20T14:05:00Z","description":"Latency rose.","evidenceIds":["E1"]}],
        "findings":[{"title":"Latency rose","description":"It doubled.","importance":"High","evidenceIds":["E1"]}],
        "hypotheses":[{"id":"hypothesis-1","title":"Slow database","description":"Queries waited.","reasoning":"The logs name timeouts.",
        "confidence":"Medium","supportingEvidenceIds":["E1"],"contradictingEvidenceIds":["E2"],
        "wouldConfirm":["Slow query log"],"wouldDisprove":["Fast queries"]}],
        "correlations":[{"title":"Same time","description":"Both rose.","relationship":"TemporalCorrelation","confidence":"Low",
        "evidenceIds":["E1","E2"]}],
        "recommendedActions":[{"title":"Add an index","description":"Index the lookup.","type":"Mitigation","area":"Data","priority":"High",
        "relatedHypothesisIds":["hypothesis-1"],"evidenceIds":[],"validation":"Latency falls."}],
        "missingInformation":[],"limitations":[],"overallConfidence":{"level":"Medium","explanation":"One source."}}
        """)!.AsObject();
}
