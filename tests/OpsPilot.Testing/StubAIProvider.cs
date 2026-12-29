using System.Collections.Concurrent;
using System.Text.Json;
using OpsPilot.AI.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Testing;

public sealed class StubAIProvider : IAIProvider
{
    public string Name => "Stub";

    public string Model { get; init; } = "stub-model";

    public ConcurrentQueue<AIRequest> Requests { get; } = new();

    public Func<AIRequest, CancellationToken, Task<Result<AICompletion>>> Answer { get; set; } =
        (request, _) => Task.FromResult<Result<AICompletion>>(Completion(Report(EvidenceNames(request))));

    public Task<Result<AICompletion>> CompleteAsync(AIRequest request, CancellationToken cancellationToken)
    {
        this.Requests.Enqueue(request);

        return this.Answer(request, cancellationToken);
    }

    public static AICompletion Completion(string text, AIFinishReason reason = AIFinishReason.Completed) =>
        new(text, reason, 100, 20);

    public static string[] EvidenceNames(AIRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var context = JsonDocument.Parse(request.Messages[0].Text);

        return [.. context.RootElement.GetProperty("evidence").EnumerateArray().Select(x => x.GetProperty("id").GetString()!)];
    }

    public static string Report(params string[] evidence)
    {
        string ids = JsonSerializer.Serialize(evidence);

        return $$$"""
            {"schemaVersion":"1.2","summary":"The API was slow.","problemStatement":"Users waited for the API.",
            "plainExplanation":"The database probably answered too slowly.",
            "causeChain":[{"statement":"Users waited for the API","explanation":"The log shows slow answers. They point to the database.","evidenceIds":{{{ids}}}},
            {"statement":"Queries waited for the database","explanation":"The database is the last step that the evidence shows.","evidenceIds":{{{ids}}}}],
            "severityAssessment":{"level":"Medium","explanation":"Some requests were slow."},
            "impact":[{"description":"Slow requests.","evidenceIds":{{{ids}}}}],
            "timeline":[{"time":"2026-12-20T14:05:00Z","description":"Latency rose.","evidenceIds":{{{ids}}}}],
            "findings":[{"title":"Latency rose","description":"It doubled.","importance":"High","evidenceIds":{{{ids}}}}],
            "hypotheses":[{"id":"hypothesis-1","title":"Slow database","description":"Queries waited.","reasoning":"The logs name timeouts.",
            "confidence":"Medium","supportingEvidenceIds":{{{ids}}},"contradictingEvidenceIds":[],"wouldConfirm":["Slow query log"],"wouldDisprove":["Fast queries"]}],
            "correlations":[],
            "recommendedActions":[{"title":"Add an index","description":"Index the lookup.","type":"Mitigation","area":"Data","priority":"High",
            "relatedHypothesisIds":["hypothesis-1"],"evidenceIds":{{{ids}}},"validation":"Latency falls."}],
            "missingInformation":[{"description":"Database metrics","whyItMatters":"They would confirm it.","suggestedSource":"PostgreSQL"}],
            "limitations":["Short window."],"overallConfidence":{"level":"Medium","explanation":"One source."}}
            """;
    }

    public static InvestigationResult Result(Guid workspaceId, Guid investigationId, DateTimeOffset createdAt) =>
        new(
            workspaceId,
            investigationId,
            1,
            new AnalysisOrigin("Stub", "stub-model", AnalysisPrompt.Version),
            "1.2",
            Report(Guid.NewGuid().ToString()),
            new AnalysisUsage(100, 20, TimeSpan.FromSeconds(1)),
            new EvidenceCoverage(1, 1),
            createdAt
        );
}
