using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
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
        await using TestWorker worker = await StartAsync(database, prometheus.Address);
        await SetDefaultAsync(worker, await AddProviderAsync(database, worker, provider, model.Address));

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Completed");

        string request = Assert.Single(model.Requests);
        Assert.StartsWith($"POST {path} HTTP/1.1", request, StringComparison.Ordinal);
        Assert.Contains(header, request, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, await database.CountAsync("SELECT count(*) FROM investigation_results"));
        Assert.Equal(1, await database.CountAsync($"SELECT count(*) FROM analysis_requests WHERE provider = '{provider}' AND model = 'test-model'"));
        Assert.Contains("answered with model", worker.Logs.Text, StringComparison.Ordinal);
        await AssertKeyIsNowhereAsync(database, worker);
    }

    [Fact]
    public async Task Worker_ShouldNeitherLogNorStoreTheErrorTextOfTheProvider()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using var model = new ProviderStub(ProviderStub.Respond(400, $$"""{"error":"{{Telemetry}} {{ApiKey}}"}"""));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, prometheus.Address);
        await SetDefaultAsync(worker, await AddProviderAsync(database, worker, "OpenAICompatible", model.Address));

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");

        InvestigationRow failed = await database.InvestigationAsync(id);
        Assert.Equal("Analysis.RequestRejected", failed.FailureCode);
        Assert.DoesNotContain("sentinel", failed.FailureMessage, StringComparison.Ordinal);
        Assert.Equal(1, await database.CountAsync("SELECT count(*) FROM analysis_requests"));
        await AssertKeyIsNowhereAsync(database, worker);
    }

    [Fact]
    public async Task Worker_ShouldNotSendEvidenceToAnAddressThatOnlyIntegrationsMayUse()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using var model = new ProviderStub(ProviderStub.Json("{}"));
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, prometheus.Address, allowLoopbackForAI: false);
        await SetDefaultAsync(worker, await AddProviderAsync(database, worker, "OpenAICompatible", model.Address));

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");

        Assert.Equal("Analysis.ProviderUnavailable", (await database.InvestigationAsync(id)).FailureCode);
        Assert.Empty(model.Requests);
        Assert.NotEmpty(prometheus.Requests);
    }

    [Fact]
    public async Task Worker_ShouldSwitchBetweenProvidersAndKeepBothResults_WithoutARestart()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using ProviderStub hosted = Model("Anthropic");
        await using ProviderStub local = Model("OpenAICompatible");
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, prometheus.Address);
        Guid first = await AddProviderAsync(database, worker, "Anthropic", hosted.Address);
        Guid second = await AddProviderAsync(database, worker, "OpenAICompatible", local.Address);
        await SetDefaultAsync(worker, first);

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Completed");
        int queries = prometheus.Requests.Count;
        await database.StartAnalysisRunAsync(id, second);
        await Wait.UntilAsync(
            async () => await database.CountAsync("SELECT count(*) FROM analysis_runs WHERE status = 'Completed'") == 1,
            "the second analysis is completed"
        );

        Assert.Equal(queries, prometheus.Requests.Count);
        Assert.Equal(EvidenceNames(Assert.Single(hosted.Requests)), EvidenceNames(Assert.Single(local.Requests)));
        Assert.Equal(1, await database.CountAsync("SELECT count(DISTINCT context) FROM analysis_requests"));
        Assert.Equal(2, await database.CountAsync("SELECT count(DISTINCT ai_provider_id) FROM investigation_results"));

        await SetDefaultAsync(worker, second);
        await database.WaitForStatusAsync(await database.CreateInvestigationAsync(), "Completed");
        Assert.Single(hosted.Requests);
        Assert.Equal(2, local.Requests.Count);
        await AssertKeyIsNowhereAsync(database, worker);
    }

    [Fact]
    public async Task Worker_ShouldNeverCallAnotherProvider_WhenTheChosenOneFails()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using var failing = new ProviderStub(ProviderStub.Json("{}", 503));
        await using ProviderStub healthy = Model("Anthropic");
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, prometheus.Address);
        await SetDefaultAsync(worker, await AddProviderAsync(database, worker, "OpenAICompatible", failing.Address));
        await AddProviderAsync(database, worker, "Anthropic", healthy.Address);

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");

        Assert.Equal("Analysis.ProviderUnavailable", (await database.InvestigationAsync(id)).FailureCode);
        Assert.True(failing.Requests.Count > 1);
        Assert.Empty(healthy.Requests);
    }

    [Fact]
    public async Task Worker_ShouldSendNothing_WhenTheWorkspaceDidNotConsentToTheProvider()
    {
        await using var prometheus = new ProviderStub(ProviderStub.Json(Metrics()));
        await using ProviderStub model = Model("Anthropic");
        await using ProviderStub consented = Model("OpenAICompatible");
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await StartAsync(database, prometheus.Address);
        await SetDefaultAsync(worker, await AddProviderAsync(database, worker, "Anthropic", model.Address, consent: false));
        await AddProviderAsync(database, worker, "OpenAICompatible", consented.Address);

        Guid id = await database.CreateInvestigationAsync();
        await database.WaitForStatusAsync(id, "Failed");

        Assert.Equal("Analysis.NotConsented", (await database.InvestigationAsync(id)).FailureCode);
        Assert.Empty(model.Requests);
        Assert.Empty(consented.Requests);
    }

    [Theory]
    [InlineData("no longer used", "AiProvider:Provider", "Anthropic")]
    [InlineData("no longer used", "AiProvider:ApiKey", ApiKey)]
    [InlineData("AnalysisTimeLimitSeconds", "AiLimits:MaximumTimeoutSeconds", "361")]
    [InlineData("AiLimits", "AiLimits:MaximumInputTokens", "10")]
    [InlineData("Security:AiEndpoints", "Security:AiEndpoints:AllowedNetworks:0", "10.0.0.0")]
    public async Task Worker_ShouldNotStart_WhenAISettingsAreWrongOrRemoved(string expected, string name, string value)
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();

        OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() =>
            TestWorker.StartAsync(database, extraSettings: new() { [name] = value }));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ApiKey, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Worker_ShouldStart_WhenTheRemovedSettingsAreEmpty()
    {
        await using TestDatabase database = await TestDatabase.CreateAsync();
        await using TestWorker worker = await TestWorker.StartAsync(
            database,
            extraSettings: new() { ["AiProvider:Provider"] = "", ["AiProvider:Model"] = "", ["AiProvider:BaseUrl"] = "" }
        );

        Assert.Null(worker.Services.GetService<IAIProvider>());
    }

    private static ProviderStub Model(string provider) =>
        new((request, connection, cancellationToken) =>
            ProviderStub.Json(Answer(provider, StubAIProvider.Report(EvidenceNames(request))))(request, connection, cancellationToken));

    private static async Task<TestWorker> StartAsync(TestDatabase database, Uri prometheus, bool allowLoopbackForAI = true)
    {
        await database.ExecuteAsync($"""
            UPDATE integrations SET base_url = '{prometheus.GetLeftPart(UriPartial.Authority)}';
            UPDATE workspaces SET ai_analysis_enabled = true
            """);

        return await TestWorker.StartAsync(
            database,
            extraSettings: new()
            {
                ["Security:CredentialEncryption:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            },
            configureServices: services =>
            {
                services.AddScoped<IInvestigationSteps, InvestigationSteps>();
                services.AddSingleton<IAddressPolicy, LoopbackPolicy>();
                services.AddSingleton<IAIEndpointPolicy, LoopbackPolicy>();
                if (allowLoopbackForAI)
                {
                    services.AddKeyedSingleton<IAddressPolicy, LoopbackPolicy>(EndpointOptions.AISection);
                }
            }
        );
    }

    private static async Task<Guid> AddProviderAsync(TestDatabase database, TestWorker worker, string kind, Uri address, bool consent = true)
    {
        await using AsyncServiceScope scope = worker.Services.CreateAsyncScope();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        HttpEndpoint endpoint = Assert.IsType<HttpEndpoint>(HttpEndpoint.Create(
            new Uri(address, kind == "Anthropic" ? "" : "v1").AbsoluteUri,
            AIProviderConnectionErrors.InvalidBaseUrl
        ).Value);
        AIProviderConnection provider = Assert.IsType<AIProviderConnection>(AIProviderConnection.Create(
            TestDatabase.WorkspaceId,
            kind,
            Enum.Parse<AIProviderKind>(kind),
            endpoint,
            "test-model",
            AIProviderLimits.Of(240, 32_000, 16_000),
            now
        ).Value);
        provider.SetApiKey(
            Assert.IsType<ProtectedCredentials>(
                scope.ServiceProvider.GetRequiredService<AIProviderConnector>().ProtectApiKey(provider, endpoint, ApiKey).Value),
            now
        );
        if (consent)
        {
            provider.GrantConsent(database.UserId, now);
        }

        scope.ServiceProvider.GetRequiredService<IAIProviderRepository>().Add(provider);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return provider.Id;
    }

    private static async Task SetDefaultAsync(TestWorker worker, Guid providerId)
    {
        await using AsyncServiceScope scope = worker.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IWorkspaceAISettings>()
            .SetDefaultProviderAsync(TestDatabase.WorkspaceId, providerId, TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task AssertKeyIsNowhereAsync(TestDatabase database, TestWorker worker)
    {
        AssertNothingIsLogged(worker);
        foreach (string table in new[]
        {
            "ai_providers", "analysis_requests", "analysis_runs", "audit_events", "background_jobs", "evidence",
            "investigation_results", "investigations",
        })
        {
            Assert.Equal(0, await database.CountAsync($"SELECT count(*) FROM {table} x WHERE x::text LIKE '%{ApiKey}%'"));
        }

        Assert.Equal(0, await database.CountAsync(
            $"SELECT count(*) FROM ai_providers WHERE encode(encrypted_api_key, 'escape') LIKE '%{ApiKey}%'"));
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
    private sealed class LoopbackPolicy : IAddressPolicy, IAIEndpointPolicy
    {
        public bool Allows(string host, IPAddress address) => IPAddress.IsLoopback(address);

        public bool AllowsConfiguration(HttpEndpoint endpoint) => true;
    }
}
