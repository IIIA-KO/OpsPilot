using System.Text.Json;
using System.Text.Json.Nodes;
using OpsPilot.Application.Analysis;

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
        string stored = AnalysisReportReader.Serialize(report);
        Assert.Equal(stored, AnalysisReportReader.Serialize(AnalysisReportReader.Restore(stored)));
        Assert.True(JsonElement.DeepEquals(
            JsonElement.Parse(Valid().ToJsonString()),
            JsonElement.Parse(stored.Replace("+00:00", "Z", StringComparison.Ordinal))
        ));
    }

    [Theory]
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
        var unknown = Guid.NewGuid();
        report[list]![0]![property] = new JsonArray((property.StartsWith("contradicting", StringComparison.Ordinal) ? Second : First).ToString(), unknown.ToString());

        AssertRejected(report, $"$.{list}[0].{property}: cites {unknown}, which is not in the evidence array");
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
        report["correlations"]![0]!["evidenceIds"] = new JsonArray(First.ToString(), First.ToString());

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
        report["hypotheses"]![0]!["contradictingEvidenceIds"] = new JsonArray(First.ToString());
        report["hypotheses"]!.AsArray().Add(report["hypotheses"]![0]!.DeepClone());
        report["recommendedActions"]![0]!["relatedHypothesisIds"] = new JsonArray("hypothesis-9");

        AssertRejected(
            report,
            "$.hypotheses[0]: cites the same item as supporting and contradicting",
            "$.hypotheses[1]: cites the same item as supporting and contradicting",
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
        CheckedReport read = AnalysisReportReader.Read(text, [First]);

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

    private static CheckedReport Read(JsonObject report) => AnalysisReportReader.Read(report.ToJsonString(), [First, Second]);

    private static void AssertRejected(JsonObject report, params string[] problems)
    {
        CheckedReport read = Read(report);

        Assert.Null(read.Report);
        Assert.Equal(problems.Length, read.Problems.Count);
        Assert.All(problems, x => Assert.Contains(read.Problems, y => y.StartsWith(x, StringComparison.Ordinal)));
    }

    private static JsonObject Valid() => JsonNode.Parse($$$"""
        {"schemaVersion":"1.0","summary":"The API was slow.","severityAssessment":{"level":"Medium","explanation":"Some requests."},
        "impact":[{"description":"Slow requests.","evidenceIds":["{{{First}}}"]}],
        "timeline":[{"time":"2026-12-20T14:05:00Z","description":"Latency rose.","evidenceIds":["{{{First}}}"]}],
        "findings":[{"title":"Latency rose","description":"It doubled.","importance":"High","evidenceIds":["{{{First}}}"]}],
        "hypotheses":[{"id":"hypothesis-1","title":"Slow database","description":"Queries waited.","reasoning":"The logs name timeouts.",
        "confidence":"Medium","supportingEvidenceIds":["{{{First}}}"],"contradictingEvidenceIds":["{{{Second}}}"],
        "wouldConfirm":["Slow query log"],"wouldDisprove":["Fast queries"]}],
        "correlations":[{"title":"Same time","description":"Both rose.","relationship":"TemporalCorrelation","confidence":"Low",
        "evidenceIds":["{{{First}}}","{{{Second}}}"]}],
        "recommendedActions":[{"title":"Add an index","description":"Index the lookup.","type":"Mitigation","priority":"High",
        "relatedHypothesisIds":["hypothesis-1"],"evidenceIds":[],"validation":"Latency falls."}],
        "missingInformation":[],"limitations":[],"overallConfidence":{"level":"Medium","explanation":"One source."}}
        """)!.AsObject();
}
