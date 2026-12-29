using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using OpsPilot.AI.Abstractions;
using OpsPilot.AI.Anthropic;
using OpsPilot.AI.OpenAICompatible;
using OpsPilot.Application.Analysis;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Infrastructure.AI;
using OpsPilot.Infrastructure.Http;

namespace OpsPilot.AI.Tests.Evaluation;

// Asks a real model, which can cost money, so it runs only when AI_EVALUATION_PROVIDER is set. See TESTING.md section 12.7.
public sealed class LiveModelTests
{
    public static TheoryData<string> AllIncidents => [.. Incidents.Ids];

    [Theory]
    [MemberData(nameof(AllIncidents))]
    public async Task Model_ShouldAnalyzeIncident(string id)
    {
        string? provider = Setting("PROVIDER");
        Assert.SkipWhen(provider is null, "AI_EVALUATION_PROVIDER is not set.");
        Assert.SkipWhen(Setting("INCIDENT") is { } only && only != id, "AI_EVALUATION_INCIDENT names another incident.");
        bool isAnthropic = provider == AnthropicProvider.ProviderName;
        var settings = new AIProviderSettings
        {
            Kind = isAnthropic ? AIProviderKind.Anthropic : AIProviderKind.OpenAICompatible,
            Model = Setting("MODEL")!,
            BaseUri = new Uri(Setting("BASE_URL") ?? AIProviderSettings.AnthropicBaseUrl),
            ApiKey = Setting("API_KEY"),
            Timeout = TimeSpan.FromMinutes(10),
            MaximumOutputTokens = isAnthropic ? 32_000 : 16_000,
        };
        var logger = new RecordingLogger();
        using var client = new AIHttpClient(new AnyAddress(), new HostResolver(), new AILimits(), TimeProvider.System, logger);
        IAIProvider model = isAnthropic
            ? new AnthropicProvider(client, settings)
            : new OpenAICompatibleProvider(client, settings);

        long started = Stopwatch.GetTimestamp();
        var evaluator = new Evaluator(Incidents.Get(id), model, logger);
        Evaluation evaluation = await evaluator.RunAsync(TestContext.Current.CancellationToken);

        logger.Lines.AddRange(evaluator.Requested.Select(x =>
            $"Round {x.Round}: {x.Signal} of {x.ServiceName}, {x.From:HH:mm:ss} to {x.To:HH:mm:ss}: {x.Outcome}, {x.ItemCount} item(s). {x.ErrorCode} Reason: {x.Reason}"));
        Record(id, settings.Model, evaluation, logger.Lines, Stopwatch.GetElapsedTime(started));
        logger.Lines.ForEach(x => TestContext.Current.TestOutputHelper?.WriteLine(x));
        Assert.Empty(evaluation.Problems);
    }

    private static void Record(string id, string? model, Evaluation evaluation, IReadOnlyList<string> log, TimeSpan duration)
    {
        string line = string.Create(
            CultureInfo.InvariantCulture,
            $"| {id} | {(evaluation.Problems.Count == 0 ? "Pass" : string.Join("; ", evaluation.Problems))} | {evaluation.Calls} | {evaluation.ClaimsWithUnknownNumbers} of {evaluation.Claims} | {evaluation.Report?.OverallConfidence.Level.ToString() ?? "-"} | {duration.TotalSeconds:0} s |"
        );
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        if (Setting("OUTPUT") is { } folder)
        {
            string name = $"{model?.Replace(':', '-').Replace('/', '-')}.{AnalysisPrompt.Version}.data-{Incidents.Version}.{id}";
            File.WriteAllText(Path.Combine(folder, $"{name}.md"), line);
            File.WriteAllLines(Path.Combine(folder, $"{name}.log.txt"), log);
            File.WriteAllText(
                Path.Combine(folder, $"{name}.json"),
                evaluation.Report is { } report ? JsonSerializer.Serialize(RcaDraft.From(report)) : "null"
            );
        }
    }

    private static string? Setting(string name) =>
        Environment.GetEnvironmentVariable($"AI_EVALUATION_{name}") is { Length: > 0 } value ? value : null;

    // The person who runs the evaluation chooses the address, and only made-up incidents are sent.
    private sealed class AnyAddress : IAddressPolicy
    {
        public bool Allows(string host, IPAddress address) => true;
    }
}
