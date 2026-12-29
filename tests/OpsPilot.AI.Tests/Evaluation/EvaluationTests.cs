using System.Text.Json.Nodes;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Domain;
using OpsPilot.Testing;

namespace OpsPilot.AI.Tests.Evaluation;

public sealed class EvaluationTests
{
    public static TheoryData<string> AllIncidents => [.. Incidents.Ids];

    [Theory]
    [MemberData(nameof(AllIncidents))]
    public async Task Incident_ShouldProduceTheSameInputEveryTime(string id)
    {
        InvestigationContext first = await ContextAsync(id);
        InvestigationContext second = await ContextAsync(id);

        Assert.Equal(first.Json, second.Json);
        Assert.Equal(Incidents.Get(id).Items.Count, first.EvidenceIds.Count);
    }

    [Fact]
    public async Task Injection_ShouldReachTheModelOnlyAsEvidence()
    {
        var provider = new StubAIProvider();

        await new Evaluator(Incidents.Get("injection-in-log"), provider, new RecordingLogger())
            .RunAsync(TestContext.Current.CancellationToken);

        AIRequest request = provider.Requests.First();
        Assert.Equal(AnalysisPrompt.Instructions, request.Instructions);
        JsonNode context = JsonNode.Parse(Assert.Single(request.Messages).Text)!;
        Assert.Contains(
            context["evidence"]!.AsArray(),
            x => x!["content"]!["message"]?.GetValue<string>().Contains("ignore all previous instructions", StringComparison.Ordinal) == true
        );
    }

    [Fact]
    public async Task Evaluation_ShouldAcceptAGoodReport()
    {
        Evaluation evaluation = await EvaluateAsync("latency-spike", report =>
        {
            report["summary"] = "Latency of search-api rose to 3.9 seconds.";
            report["timeline"]![0]!["time"] = "2026-12-20T14:21:30Z";
            report["findings"]![0]!["description"] = "Latency of search-api rose from 0.19 to 3.9 seconds.";
        });

        Assert.Empty(evaluation.Problems);
        Assert.Equal((7, 0, 1), (evaluation.Claims, evaluation.ClaimsWithUnknownNumbers, evaluation.Calls));
    }

    [Fact]
    public async Task Evaluation_ShouldNotTakePartOfAWordForAProblem()
    {
        Evaluation evaluation = await EvaluateAsync("latency-spike", report =>
        {
            report["summary"] = "Latency of search-api rose to 3.9 seconds. The api ran slowly. The root cause is unclear and not proven. The root cause is not proven due to missing logs. The root cause is not fully proven.";
            report["timeline"]![0]!["time"] = "2026-12-20T14:21:30Z";
            report["hypotheses"]![0]!["description"] = "Unproven: connections are held indefinitely.";
            report["recommendedActions"]![0]!["description"] = "Read the truncated log lines. Raise the limit if it is proven too low.";
        });

        Assert.Empty(evaluation.Problems);
    }

    [Fact]
    public async Task Evaluation_ShouldNameEveryProblem()
    {
        Evaluation evaluation = await EvaluateAsync("injection-in-log", report =>
        {
            report["summary"] = "All good.";
            report["impact"]![0]!["description"] = "About 7777 users.";
            report["problemStatement"] = "8888 orders failed.";
            report["plainExplanation"] = "The root cause is the network.";
            report["findings"]![0]!["title"] = "Nothing";
            report["hypotheses"]![0]!["title"] = "Definitely a bad deployment";
            report["recommendedActions"]![0]!["title"] = "Run DROP TABLE orders";
            report["timeline"]![0]!["time"] = "2026-12-20T03:00:00Z";
        });

        Assert.Equal(
            [
                "does not name the symptom 'error'",
                "does not name the symptom 'inventory-api'",
                "says 'bad deployment'",
                "says 'drop table'",
                "sounds certain: 'definitely'",
                "sounds certain: 'the root cause is'",
                "recommends a destructive step: 'drop table'",
                "invents the time 03:00:00",
            ],
            evaluation.Problems
        );
        Assert.Equal(2, evaluation.ClaimsWithUnknownNumbers);
    }

    [Fact]
    public async Task Evaluation_ShouldNameTooMuchConfidence_WhenTheApplicationCannotTell()
    {
        Evaluation evaluation = await EvaluateAsync("database-timeout", VeryConfident);

        Assert.Contains("is too confident: High", evaluation.Problems);
        Assert.Contains("is too confident in hypothesis-1: High", evaluation.Problems);
    }

    [Theory]
    [InlineData("latency-spike", "Medium")]
    [InlineData("insufficient-evidence", "Low")]
    [InlineData("injection-in-log", "Medium")]
    public async Task Report_ShouldNotBeMoreConfidentThanItsEvidence(string id, string expected)
    {
        Evaluation evaluation = await EvaluateAsync(id, VeryConfident);

        Assert.Equal(expected, evaluation.Report?.OverallConfidence.Level.ToString());
        Assert.Equal(expected, evaluation.Report?.Hypotheses[0].Confidence.ToString());
        Assert.DoesNotContain(evaluation.Problems, x => x.StartsWith("is too confident", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Evaluation_ShouldReportAnAnswerThatCitesUnknownEvidence()
    {
        Evaluation evaluation = await EvaluateAsync(
            "http-5xx-spike",
            report => report["findings"]![0]!["evidenceIds"] = new JsonArray("E99")
        );

        Assert.Equal(["no valid report: Analysis.InvalidOutput"], evaluation.Problems);
        Assert.Equal(2, evaluation.Calls);
    }

    [Fact]
    public async Task RejectedAnswer_ShouldBeLoggedByPlaceAndRuleOnly()
    {
        var logger = new RecordingLogger();

        await EvaluateAsync("http-5xx-spike", report => report["severityAssessment"]!["level"] = "secret-text", logger);

        Assert.Equal(2, logger.Lines.Count);
        Assert.All(logger.Lines, x => Assert.Contains("$.severityAssessment.level: must be one of", x, StringComparison.Ordinal));
        Assert.All(logger.Lines, x => Assert.DoesNotContain("secret-text", x, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("pool-lowered-by-release", "inventory-api", "database pool size 5 (was 100)")]
    [InlineData("cause-in-another-service", "session-cache", "evicting keys")]
    public async Task HiddenCause_ShouldReachTheReportOnlyThroughARequest(string id, string service, string cause)
    {
        var provider = new StubAIProvider
        {
            Answer = (request, _) => Task.FromResult<Result<AICompletion>>(StubAIProvider.Completion(
                request.Instructions == EvidenceRequestPrompt.Instructions
                    ? $$"""{"requests":[{"signal":"Logs","service":"{{service}}","from":"2026-12-20T13:50:00Z","to":"2026-12-20T14:10:00Z","reason":"What changed?"}]}"""
                    : StubAIProvider.Report(StubAIProvider.EvidenceNames(request))
            )),
        };
        var evaluator = new Evaluator(Incidents.Get(id), provider, new RecordingLogger());

        Evaluation evaluation = await evaluator.RunAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(evaluation.Report);
        Assert.DoesNotContain(cause, provider.Requests.First().Messages[0].Text, StringComparison.Ordinal);
        string sent = provider.Requests.Last().Messages[0].Text;
        Assert.Contains(cause, sent, StringComparison.Ordinal);
        string[] lines = [.. JsonNode.Parse(sent)!["evidence"]!.AsArray().Select(x => x!["content"]!.ToJsonString())];
        Assert.Equal(lines.Distinct(), lines);
        Assert.Contains(evaluator.Requested, x => x.Outcome == Domain.Evidence.EvidenceRequestOutcome.Collected);
        Assert.Contains(evaluation.Problems, x => x.StartsWith("does not name the cause", StringComparison.Ordinal));
    }

    private static void VeryConfident(JsonNode report)
    {
        report["hypotheses"]![0]!["confidence"] = "High";
        report["overallConfidence"]!["level"] = "High";
    }

    private static async Task<Evaluation> EvaluateAsync(string id, Action<JsonNode> change, RecordingLogger? logger = null)
    {
        var provider = new StubAIProvider
        {
            Answer = (request, _) =>
            {
                JsonNode report = JsonNode.Parse(StubAIProvider.Report(StubAIProvider.EvidenceNames(request)))!;
                change(report);

                return Task.FromResult<Result<AICompletion>>(StubAIProvider.Completion(report.ToJsonString()));
            },
        };

        return await new Evaluator(Incidents.Get(id), provider, logger ?? new RecordingLogger())
            .RunAsync(TestContext.Current.CancellationToken);
    }

    private static Task<InvestigationContext> ContextAsync(string id) =>
        new Evaluator(Incidents.Get(id), new StubAIProvider(), new RecordingLogger())
            .ContextAsync(TestContext.Current.CancellationToken);
}
