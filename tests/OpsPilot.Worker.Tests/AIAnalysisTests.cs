using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Infrastructure.Http;
using OpsPilot.Testing;

namespace OpsPilot.Worker.Tests;

public sealed class AIAnalysisTests
{
    private const string ApiKey = "sentinel-ai-key";
    private const string Telemetry = "sentinel-telemetry-text";

    [Theory]
    [InlineData("OpenAICompatible", "/v1/chat/completions", "Authorization: Bearer " + ApiKey)]
    [InlineData("Anthropic", "/v1/messages", "x-api-key: " + ApiKey)]
    public async Task Worker_ShouldCompleteInvestigationWithTheConfiguredProvider(string provider, string path, string header)
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using var model = new ProviderStub((request, connection, cancellationToken) =>
            ProviderStub.Json(Answer(provider, StubAIProvider.Report(EvidenceNames(request))))(request, connection, cancellationToken));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, provider, model.Address, prometheus.Address);

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Completed");

        string request = Assert.Single(model.Requests);
        Assert.StartsWith($"POST {path} HTTP/1.1", request, StringComparison.Ordinal);
        Assert.Contains(header, request, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await database.CountAsync("SELECT count(*) FROM investigation_results"));
        Assert.Equal(1, await database.CountAsync($"SELECT count(*) FROM analysis_requests WHERE provider = '{provider}' AND model = 'test-model'"));
        Assert.Contains("answered with model", worker.Logs.Text, StringComparison.Ordinal);
        AssertNothingIsLogged(worker);
    }

    [Fact]
    public async Task Worker_ShouldNeitherLogNorStoreTheErrorTextOfTheProvider()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using var model = new ProviderStub(ProviderStub.Respond(400, $$"""{"error":"{{Telemetry}} {{ApiKey}}"}"""));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, "OpenAICompatible", model.Address, prometheus.Address);

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");

        InvestigationRow failed = await database.InvestigationAsync(id);
        Assert.Equal("Analysis.RequestRejected", failed.FailureCode);
        Assert.DoesNotContain("sentinel", failed.FailureMessage, StringComparison.Ordinal);
        Assert.Equal(1, await database.CountAsync("SELECT count(*) FROM analysis_requests"));
        AssertNothingIsLogged(worker);
    }

    [Fact]
    public async Task Worker_ShouldNotSendEvidenceToAnAddressThatOnlyIntegrationsMayUse()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using var model = new ProviderStub(ProviderStub.Json("{}"));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(
            database, "OpenAICompatible", model.Address, prometheus.Address, allowLoopbackForAI: false);

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");

        Assert.Equal("Analysis.ProviderUnavailable", (await database.InvestigationAsync(id)).FailureCode);
        Assert.Empty(model.Requests);
        Assert.NotEmpty(prometheus.Requests);
    }

    [Theory]
    [InlineData("Provider", "Model", "gpt")]
    [InlineData("Provider must be", "Provider", "openai")]
    [InlineData("Model", "Provider", "OpenAICompatible", "BaseUrl", "https://ai.example.com")]
    [InlineData("BaseUrl", "Provider", "OpenAICompatible", "Model", "gpt")]
    [InlineData("BaseUrl", "Provider", "OpenAICompatible", "Model", "gpt", "BaseUrl", "ftp://ai.example.com")]
    [InlineData("BaseUrl may use http only", "Provider", "OpenAICompatible", "Model", "gpt", "BaseUrl", "http://ai.example.com")]
    [InlineData("ApiKey", "Provider", "Anthropic", "Model", "claude")]
    [InlineData("AnalysisTimeLimitSeconds", "Provider", "Anthropic", "Model", "claude", "ApiKey", "key", "TimeoutSeconds", "301")]
    [InlineData("limit", "Provider", "Anthropic", "Model", "claude", "ApiKey", "key", "MaximumInputTokens", "10")]
    public async Task Worker_ShouldNotStart_WhenAISettingsAreWrongOrIncomplete(string expected, params string[] settings)
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();

        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() => TestWorker.StartAsync(
            database,
            extraSettings: settings.Chunk(2).ToDictionary(x => $"AiProvider:{x[0]}", x => (string?)x[1])
        ));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Worker_ShouldStartWithoutAI_WhenItsSettingsAreEmpty()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            extraSettings: new()
            {
                ["AiProvider:Provider"] = "",
                ["AiProvider:Model"] = "",
                ["AiProvider:BaseUrl"] = "",
                ["AiProvider:ApiKey"] = "",
            }
        );

        Assert.Null(worker.Services.GetService<IAIProvider>());
    }

    private static async Task<TestWorker> StartAsync(
        TestDatabase database,
        string provider,
        Uri model,
        Uri prometheus,
        bool allowLoopbackForAI = true
    )
    {
        await database.ExecuteAsync($"""
            UPDATE integrations SET base_url = '{prometheus.GetLeftPart(UriPartial.Authority)}';
            UPDATE workspaces SET ai_analysis_enabled = true
            """);

        return await TestWorker.StartAsync(
            database,
            extraSettings: new()
            {
                ["AiProvider:Provider"] = provider,
                ["AiProvider:Model"] = "test-model",
                ["AiProvider:BaseUrl"] = new Uri(model, provider == "Anthropic" ? "" : "v1").AbsoluteUri,
                ["AiProvider:ApiKey"] = ApiKey,
                ["Security:AiEndpoints:AllowedNetworks:0"] = "127.0.0.0/8",
            },
            configureServices: services =>
            {
                services.AddScoped<IInvestigationSteps, InvestigationSteps>();
                services.AddSingleton<IAddressPolicy, LoopbackPolicy>();
                if (allowLoopbackForAI)
                {
                    services.AddKeyedSingleton<IAddressPolicy, LoopbackPolicy>(EndpointOptions.AISection);
                }
            }
        );
    }

    private static void AssertNothingIsLogged(TestWorker worker)
    {
        Assert.DoesNotContain(ApiKey, worker.Logs.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Telemetry, worker.Logs.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("schemaVersion", worker.Logs.Text, StringComparison.Ordinal);
    }

    private static string Metrics()
    {
        string time = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

        return $$$"""{"status":"success","data":{"resultType":"matrix","result":[{"metric":{"service":"{{{Telemetry}}}"},"values":[[{{{time}}},"1.5"]]}]}}""";
    }

    private static string[] EvidenceNames(string request)
    {
        var body = JsonElement.Parse(request[request.IndexOf('{', StringComparison.Ordinal)..]);
        string context = body.GetProperty("messages").EnumerateArray()
            .Single(x => x.GetProperty("role").GetString() == "user").GetProperty("content").GetString()!;

        return StubAIProvider.EvidenceNames(new AIRequest("", [new AIMessage(AIRole.User, context)], ""));
    }

    private static string Answer(string provider, string report) =>
        provider == "Anthropic"
            ? JsonSerializer.Serialize(new { content = new[] { new { type = "text", text = report } }, stop_reason = "end_turn" })
            : JsonSerializer.Serialize(new { choices = new[] { new { finish_reason = "stop", message = new { content = report } } } });

    // The provider stub listens on loopback, which the real policy always blocks.
    private sealed class LoopbackPolicy : IAddressPolicy
    {
        public bool Allows(string host, IPAddress address) => IPAddress.IsLoopback(address);
    }
}
