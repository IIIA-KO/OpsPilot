using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;

namespace OpsPilot.Application.Tests.Analysis;

public sealed class ConfidenceLimitsTests
{
    private static readonly Guid FirstLog = Guid.NewGuid();
    private static readonly Guid SecondLog = Guid.NewGuid();
    private static readonly Guid FirstMetric = Guid.NewGuid();
    private static readonly Guid SecondMetric = Guid.NewGuid();

    [Fact]
    public void Apply_ShouldKeepHigh_WhenNothingLimitsIt()
    {
        AnalysisReport report = Report(Rating.High, Cause(Rating.High, [FirstLog, FirstMetric]));

        Assert.Same(report, ConfidenceLimits.Apply(report, Context()));
    }

    [Fact]
    public void Apply_ShouldLowerToLow_WhenOneMetricSupportsTheCause()
    {
        AssertLowered(Cause(Rating.Medium, [FirstMetric, FirstMetric]), Context(), Rating.Low, "only one metric");
    }

    [Fact]
    public void Apply_ShouldLowerToMedium_WhenOneLogLineSupportsTheCause()
    {
        AssertLowered(Cause(Rating.High, [FirstLog, FirstLog]), Context(), Rating.Medium, "only one piece of evidence");
    }

    [Fact]
    public void Apply_ShouldLowerToMedium_WhenOnlyMetricsSupportTheCause()
    {
        AssertLowered(Cause(Rating.High, [FirstMetric, SecondMetric]), Context(), Rating.Medium, "only metrics");
    }

    [Fact]
    public void Apply_ShouldLowerToMedium_WhenEvidenceSpeaksAgainstTheCause()
    {
        AssertLowered(Cause(Rating.High, [FirstLog, SecondLog], FirstMetric), Context(), Rating.Medium, "speaks against it");
    }

    [Fact]
    public void Apply_ShouldLowerToMedium_WhenEvidenceIsMissing()
    {
        AssertLowered(Cause(Rating.High, [FirstLog, SecondLog]), Context(isIncomplete: true), Rating.Medium, "is missing");
    }

    [Fact]
    public void Apply_ShouldLowerToMedium_WhenTheReportNamesNoGap()
    {
        AnalysisReport report = Report(Rating.High, Cause(Rating.High, [FirstLog, SecondLog])) with { Limitations = [] };

        AnalysisReport limited = ConfidenceLimits.Apply(report, Context());

        Assert.Equal(Rating.Medium, Assert.Single(limited.Hypotheses).Confidence);
        Assert.Contains("missing or uncertain", limited.ConfidenceChanges[0].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Apply_ShouldNeverRaiseARating()
    {
        AnalysisReport report = Report(Rating.Low, Cause(Rating.Low, [FirstLog, SecondLog]));

        Assert.Same(report, ConfidenceLimits.Apply(report, Context()));
    }

    [Fact]
    public void Apply_ShouldLowerTheOverallConfidenceToThatOfTheBestCause()
    {
        AnalysisReport report = ConfidenceLimits.Apply(
            Report(Rating.High, Cause(Rating.Low, [FirstLog, SecondLog]), Cause(Rating.Medium, [FirstLog, SecondLog])),
            Context()
        );

        Assert.Equal(Rating.Medium, report.OverallConfidence.Level);
        Assert.Equal([new ConfidenceChange(null, Rating.High, Rating.Medium, "No cause in the report is rated higher.")], report.ConfidenceChanges);
    }

    [Fact]
    public void Apply_ShouldLowerTheOverallConfidenceToLow_WhenThereIsNoCause()
    {
        AnalysisReport report = ConfidenceLimits.Apply(Report(Rating.Medium), Context());

        Assert.Equal(Rating.Low, report.OverallConfidence.Level);
        Assert.Contains("names no cause", Assert.Single(report.ConfidenceChanges).Reason, StringComparison.Ordinal);
    }

    private static void AssertLowered(Hypothesis cause, InvestigationContext context, Rating expected, string reason)
    {
        AnalysisReport report = ConfidenceLimits.Apply(Report(expected, cause), context);

        Assert.Equal(cause with { Confidence = expected }, Assert.Single(report.Hypotheses));
        Assert.Equal(expected, report.OverallConfidence.Level);
        ConfidenceChange change = Assert.Single(report.ConfidenceChanges);
        Assert.Equal((cause.Id, cause.Confidence, expected), (change.HypothesisId, change.From, change.To));
        Assert.Contains(reason, change.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["Short window."], report.Limitations);
        Assert.Equal(report.ConfidenceChanges, RcaDraft.From(report).ConfidenceChanges);
    }

    private static InvestigationContext Context(bool isIncomplete = false) =>
        new("{}", [FirstLog, SecondLog, FirstMetric, SecondMetric], 4, new HashSet<Guid> { FirstMetric, SecondMetric }, isIncomplete);

    private static Hypothesis Cause(Rating confidence, Guid[] support, params Guid[] against) =>
        new("hypothesis-1", "Slow database", "Queries waited.", "The logs name timeouts.", confidence, support, against, ["a"], ["b"]);

    private static AnalysisReport Report(Rating overall, params Hypothesis[] causes) =>
        new("1.0", "Slow.", new SeverityAssessment(SeverityLevel.Low, "x"), [], [], [], causes, [], [], [], ["Short window."], new ConfidenceAssessment(overall, "x"));
}
