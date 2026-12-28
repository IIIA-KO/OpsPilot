using System.Net;
using System.Text.Json;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Api.Tests.Integrations;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.AIProviders;

public sealed class AIProviderEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private const string ApiKey = "sentinel-ai-key";
    private const string OtherKey = "sentinel-replaced-key";
    private const string Hosted = "https://ai.example.com/v1";

    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;
    private static readonly Guid WorkspaceTwo = InvestigationApiFactory.WorkspaceTwo;

    private readonly IntegrationApiFactory _factory;

    public AIProviderEndpointTests(IntegrationApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData(WorkspaceRole.Owner)]
    [InlineData(WorkspaceRole.Admin)]
    public async Task Create_ShouldReturnProviderWithoutConsentAndWithoutTheKey(WorkspaceRole role)
    {
        (HttpClient client, Guid workspaceId) = await this.WorkspaceAsync(role);
        using HttpClient _ = client;

        using HttpResponseMessage response = await PostAsync(client, List(workspaceId), Body());
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            [
                "id", "name", "provider", "model", "baseUrl", "timeoutSeconds", "maximumInputTokens", "maximumOutputTokens",
                "apiKeyConfigured", "consentedAt", "lastValidatedAt", "createdAt",
            ],
            body.EnumerateObject().Select(x => x.Name)
        );
        Assert.True(body.GetProperty("apiKeyConfigured").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("consentedAt").ValueKind);
        Assert.Equal(240, body.GetProperty("timeoutSeconds").GetInt32());
        Assert.Equal($"{List(workspaceId)}/{body.GetProperty("id").GetGuid()}", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Viewer)]
    public async Task List_ShouldHideAddresses_AndTheRestShouldBeForbidden_WhenUserIsNotOwnerOrAdmin(WorkspaceRole role)
    {
        (HttpClient admin, Guid workspaceId) = await this.WorkspaceAsync();
        using HttpClient _ = admin;
        Guid id = await CreateIdAsync(admin, workspaceId);
        using HttpClient client = this._factory.ClientFor(await this._factory.AddUserAsync(workspaceId, role));

        foreach (HttpRequestMessage request in Requests(workspaceId, id))
        {
            using (request)
            {
                using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            }
        }

        using HttpResponseMessage list = await client.GetAsync(List(workspaceId), TestContext.Current.CancellationToken);
        JsonElement item = Assert.Single((await ApiJson.ReadAsync(list)).GetProperty("items").EnumerateArray());
        Assert.Equal(["id", "name", "provider", "model", "consented"], item.EnumerateObject().Select(x => x.Name));
    }

    [Fact]
    public async Task EveryEndpoint_ShouldReturnNotFound_WhenProviderOrWorkspaceIsForeign()
    {
        (HttpClient owner, Guid foreignWorkspace) = await this.WorkspaceAsync();
        using HttpClient _ = owner;
        Guid foreignId = await CreateIdAsync(owner, foreignWorkspace);
        (HttpClient client, Guid workspaceId) = await this.WorkspaceAsync();
        using HttpClient __ = client;

        foreach (HttpRequestMessage request in Requests(foreignWorkspace, foreignId)
            .Concat(Requests(workspaceId, foreignId).Where(x => x.RequestUri!.OriginalString != List(workspaceId))))
        {
            using (request)
            {
                using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
        }

        using HttpResponseMessage list = await client.GetAsync(List(foreignWorkspace), TestContext.Current.CancellationToken);
        using HttpResponseMessage asDefault = await PutAsync(client, Settings(workspaceId), new { defaultProviderId = foreignId });
        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        Assert.Equal("AiProviders.NotFound", await CodeAsync(asDefault));
    }

    [Fact]
    public async Task EveryEndpoint_ShouldReturnUnauthorized_WhenAnonymous()
    {
        using var browser = new Browser(this._factory);
        await browser.RefreshTokenAsync();
        string item = $"{List(WorkspaceOne)}/{Guid.NewGuid()}";

        foreach ((HttpMethod method, string url) in new[]
        {
            (HttpMethod.Get, List(WorkspaceOne)), (HttpMethod.Post, List(WorkspaceOne)), (HttpMethod.Get, item),
            (HttpMethod.Put, item), (HttpMethod.Delete, item), (HttpMethod.Put, $"{item}/consent"), (HttpMethod.Post, $"{item}/test"),
        })
        {
            using HttpResponseMessage response = await browser.SendAsync(method, url, token: browser.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("other", Hosted, ApiKey, "AiProviders.InvalidProvider")]
    [InlineData("anthropic", null, null, "AiProviders.ApiKeyRequired")]
    [InlineData("openai-compatible", null, ApiKey, "AiProviders.InvalidBaseUrl")]
    [InlineData("openai-compatible", "https://user:password@ai.example.com", ApiKey, "AiProviders.InvalidBaseUrl")]
    [InlineData("openai-compatible", "http://ai.example.com", ApiKey, "AiProviders.EndpointNotAllowed")]
    [InlineData("openai-compatible", "https://127.0.0.1", ApiKey, "AiProviders.EndpointNotAllowed")]
    [InlineData("openai-compatible", "https://169.254.169.254/latest", ApiKey, "AiProviders.EndpointNotAllowed")]
    [InlineData("openai-compatible", "https://10.0.0.5", ApiKey, "AiProviders.EndpointNotAllowed")]
    [InlineData("openai-compatible", Hosted, "two words", "AiProviders.InvalidApiKey")]
    [InlineData("openai-compatible", Hosted, "", "AiProviders.InvalidApiKey")]
    public async Task Create_ShouldReturnBadRequest_WhenSettingsAreWrong(string provider, string? baseUrl, string? key, string code)
    {
        (HttpClient client, Guid workspaceId) = await this.WorkspaceAsync();
        using HttpClient _ = client;

        using HttpResponseMessage response = await PostAsync(
            client,
            List(workspaceId),
            new { name = "Provider", provider, model = "model", baseUrl, apiKey = key }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Consent_ShouldNeedTheCurrentAddressAndEndWhenItChanges()
    {
        (HttpClient client, Guid workspaceId) = await this.WorkspaceAsync();
        using HttpClient _ = client;
        Guid id = await CreateIdAsync(client, workspaceId);
        string item = $"{List(workspaceId)}/{id}";

        using HttpResponseMessage wrong = await PutAsync(client, $"{item}/consent", new { allowed = true, baseUrl = "https://seen.example.com" });
        using HttpResponseMessage without = await PutAsync(client, $"{item}/consent", new { baseUrl = Hosted });
        using HttpResponseMessage granted = await PutAsync(client, $"{item}/consent", new { allowed = true, baseUrl = Hosted });
        using HttpResponseMessage withoutKey = await PutAsync(client, item, Body("https://other.example.com", key: null));
        using HttpResponseMessage moved = await PutAsync(client, item, Body("https://other.example.com", OtherKey));

        Assert.Equal("AiProviders.AddressChanged", await CodeAsync(wrong));
        Assert.Equal(HttpStatusCode.BadRequest, without.StatusCode);
        Assert.Equal(JsonValueKind.String, (await ApiJson.ReadAsync(granted)).GetProperty("consentedAt").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, withoutKey.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await ApiJson.ReadAsync(moved)).GetProperty("consentedAt").ValueKind);
        Assert.Equal(
            "AIProvider.ApiKeyReplaced,AIProvider.ConsentGranted,AIProvider.ConsentWithdrawn,AIProvider.Created,AIProvider.Updated",
            await this._factory.ScalarAsync<string>(
                "SELECT string_agg(DISTINCT action, ',' ORDER BY action) FROM audit_events WHERE workspace_id = $1",
                workspaceId
            )
        );
        Assert.Equal(
            new Uri(Hosted).GetLeftPart(UriPartial.Authority),
            await this._factory.ScalarAsync<string>(
                "SELECT metadata->>'server' FROM audit_events WHERE action = 'AIProvider.ConsentWithdrawn' AND workspace_id = $1",
                workspaceId
            )
        );
    }

    [Fact]
    public async Task Test_ShouldRunOncePerWorkspace_AndNotBlockOthers()
    {
        var reached = new TaskCompletionSource();
        await using var silent = new ProviderStub(async (_, _, cancellationToken) =>
        {
            reached.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        });
        await using var working = new ProviderStub(ProviderStub.Json(
            """{"choices":[{"finish_reason":"stop","message":{"content":"{}"}}]}"""));
        (HttpClient client, Guid workspaceId) = await this.WorkspaceAsync();
        (HttpClient otherClient, Guid otherId) = await this.WorkspaceAsync();
        using HttpClient _ = client;
        using HttpClient __ = otherClient;
        string slow = await CreateItemAsync(client, workspaceId, silent.Port);
        string quick = await CreateItemAsync(client, workspaceId, working.Port);
        string other = await CreateItemAsync(otherClient, otherId, working.Port);
        using var stop = new CancellationTokenSource();

        Task<HttpResponseMessage> hanging = client.PostAsync(new Uri($"{slow}/test", UriKind.Relative), null, stop.Token);
        await reached.Task.WaitAsync(TestContext.Current.CancellationToken);
        using HttpResponseMessage second = await PostAsync(client, $"{quick}/test", null);
        using HttpResponseMessage elsewhere = await PostAsync(otherClient, $"{other}/test", null);
        using HttpResponseMessage details = await client.GetAsync(quick, TestContext.Current.CancellationToken);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => hanging);

        Assert.Equal("Analysis.ProviderBusy", (await ApiJson.ReadAsync(second)).GetProperty("errorCode").GetString());
        Assert.Equal("successful", (await ApiJson.ReadAsync(elsewhere)).GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, (await ApiJson.ReadAsync(details)).GetProperty("lastValidatedAt").ValueKind);
    }

    [Fact]
    public async Task Test_ShouldAskTheModelWithoutConsent_AndLeakTheKeyNowhere()
    {
        await using var working = new ProviderStub(ProviderStub.Json(
            """{"choices":[{"finish_reason":"stop","message":{"content":"{\"ok\":true}"}}]}"""));
        await using var broken = new ProviderStub(ProviderStub.Json($$"""{"error":"{{ApiKey}}"}""", 401));
        (HttpClient client, Guid workspaceId) = await this.WorkspaceAsync();
        using HttpClient _ = client;
        List<string> bodies = [];

        async Task<JsonElement> TestAsync(ProviderStub stub)
        {
            using HttpResponseMessage created = await PostAsync(
                client,
                List(workspaceId),
                Body($"http://localhost:{stub.Port}", name: $"Local {stub.Port}")
            );
            string item = $"{List(workspaceId)}/{(await ApiJson.ReadAsync(created)).GetProperty("id").GetGuid()}";
            using HttpResponseMessage tested = await PostAsync(client, $"{item}/test", null);
            using HttpResponseMessage details = await client.GetAsync(item, TestContext.Current.CancellationToken);
            foreach (HttpResponseMessage response in new[] { created, tested, details })
            {
                bodies.Add(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }

            return await ApiJson.ReadAsync(tested);
        }

        JsonElement success = await TestAsync(working);
        JsonElement failure = await TestAsync(broken);

        Assert.Equal("successful", success.GetProperty("status").GetString());
        Assert.Equal("Analysis.ProviderUnauthorized", failure.GetProperty("errorCode").GetString());
        Assert.Contains($"Authorization: Bearer {ApiKey}", Assert.Single(working.Requests), StringComparison.OrdinalIgnoreCase);
        string rows = await this._factory.ScalarAsync<string>(
            """
            SELECT (SELECT string_agg(p::text || encode(encrypted_api_key, 'escape'), ' ') FROM ai_providers p)
                || (SELECT string_agg(a::text, ' ') FROM audit_events a)
            """
        );
        Assert.Contains("AIProvider.Created", rows, StringComparison.Ordinal);
        Assert.DoesNotContain(ApiKey, rows, StringComparison.Ordinal);
        Assert.DoesNotContain(ApiKey, this._factory.Logs.Text, StringComparison.Ordinal);
        Assert.All(bodies, body => Assert.DoesNotContain(ApiKey, body, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Delete_ShouldClearTheDefaultAndFreeTheName()
    {
        (HttpClient client, Guid workspaceId) = await this.WorkspaceAsync();
        using HttpClient _ = client;
        Guid id = await CreateIdAsync(client, workspaceId);
        using HttpResponseMessage chosen = await PutAsync(client, Settings(workspaceId), new { defaultProviderId = id });
        Assert.Equal(id, (await ApiJson.ReadAsync(chosen)).GetProperty("defaultProviderId").GetGuid());
        using HttpResponseMessage taken = await PostAsync(client, List(workspaceId), Body());

        using HttpResponseMessage deleted = await client.DeleteAsync($"{List(workspaceId)}/{id}", TestContext.Current.CancellationToken);
        using HttpResponseMessage settings = await client.GetAsync(Settings(workspaceId), TestContext.Current.CancellationToken);
        using HttpResponseMessage gone = await client.GetAsync($"{List(workspaceId)}/{id}", TestContext.Current.CancellationToken);
        using HttpResponseMessage again = await PostAsync(client, List(workspaceId), Body());

        Assert.Equal("AiProviders.NameTaken", await CodeAsync(taken));
        Assert.True(deleted.IsSuccessStatusCode);
        Assert.Equal(JsonValueKind.Null, (await ApiJson.ReadAsync(settings)).GetProperty("defaultProviderId").ValueKind);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
    }

    private static string List(Guid workspaceId) => $"/api/v1/workspaces/{workspaceId}/ai-providers";

    private static string Settings(Guid workspaceId) => $"/api/v1/workspaces/{workspaceId}/ai-settings";

    private static object Body(string baseUrl = Hosted, string? key = ApiKey, string name = "Gemini") =>
        new { name, provider = "openai-compatible", model = "model", baseUrl, apiKey = key };

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object? body) =>
        client.PostAsJsonAsync(url, body, TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string url, object body) =>
        client.PutAsJsonAsync(url, body, TestContext.Current.CancellationToken);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await ApiJson.ReadAsync(response)).GetProperty("code").GetString();

    private static async Task<Guid> CreateIdAsync(HttpClient client, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostAsync(client, List(workspaceId), Body());

        return (await ApiJson.ReadAsync(response)).GetProperty("id").GetGuid();
    }

    private static async Task<string> CreateItemAsync(HttpClient client, Guid workspaceId, int port)
    {
        using HttpResponseMessage response = await PostAsync(
            client,
            List(workspaceId),
            Body($"http://localhost:{port}", name: $"Local {port}")
        );

        return $"{List(workspaceId)}/{(await ApiJson.ReadAsync(response)).GetProperty("id").GetGuid()}";
    }

    private static IEnumerable<HttpRequestMessage> Requests(Guid workspaceId, Guid id)
    {
        string item = $"{List(workspaceId)}/{id}";
        yield return new HttpRequestMessage(HttpMethod.Post, List(workspaceId)) { Content = JsonContent.Create(Body(name: "New")) };
        yield return new HttpRequestMessage(HttpMethod.Get, item);
        yield return new HttpRequestMessage(HttpMethod.Put, item) { Content = JsonContent.Create(Body()) };
        yield return new HttpRequestMessage(HttpMethod.Put, $"{item}/consent")
        {
            Content = JsonContent.Create(new { allowed = true, baseUrl = Hosted }),
        };
        yield return new HttpRequestMessage(HttpMethod.Post, $"{item}/test");
        yield return new HttpRequestMessage(HttpMethod.Delete, item);
    }

    private async Task<(HttpClient Client, Guid WorkspaceId)> WorkspaceAsync(WorkspaceRole role = WorkspaceRole.Admin)
    {
        var workspaceId = Guid.CreateVersion7();

        return (this._factory.ClientFor(await this._factory.AddUserAsync(workspaceId, role)), workspaceId);
    }
}

public sealed class AIProviderLimitTests : IClassFixture<LimitedIntegrationApiFactory>
{
    private static readonly string Url = $"/api/v1/workspaces/{InvestigationApiFactory.WorkspaceOne}/ai-providers";

    private readonly LimitedIntegrationApiFactory _factory;

    public AIProviderLimitTests(LimitedIntegrationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Create_ShouldEnforceKeyCountAndRate()
    {
        using HttpClient client = await this._factory.ManagerAsync();

        using HttpResponseMessage withKey = await CreateAsync(client, "key");
        using HttpResponseMessage first = await CreateAsync(client, null);
        using HttpResponseMessage second = await CreateAsync(client, null);
        using HttpResponseMessage limited = await CreateAsync(client, null);

        Assert.False(withKey.IsSuccessStatusCode);
        Assert.Contains("EncryptionNotConfigured", await withKey.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal("AiProviders.LimitReached", (await ApiJson.ReadAsync(second)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Theory]
    [InlineData("ai-providers/{0}/test")]
    [InlineData("investigations/{0}/analysis-runs")]
    public async Task CostlyEndpoint_ShouldHaveALimitOfItsOwn(string path)
    {
        using HttpClient client = await this._factory.ManagerAsync();
        string url = $"/api/v1/workspaces/{InvestigationApiFactory.WorkspaceOne}/{path.Replace("{0}", Guid.NewGuid().ToString(), StringComparison.Ordinal)}";
        for (int i = 0; i < 3; i++)
        {
            using HttpResponseMessage allowed = await PostAsync(client, url);
            Assert.Equal(HttpStatusCode.NotFound, allowed.StatusCode);
        }

        using HttpResponseMessage limited = await PostAsync(client, url);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url) =>
        client.PostAsJsonAsync(url, new { providerId = Guid.NewGuid() }, TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, string? apiKey) =>
        client.PostAsJsonAsync(
            Url,
            new { name = $"Model {Guid.NewGuid()}", provider = "openai-compatible", model = "model", baseUrl = "https://ai.example.com", apiKey },
            TestContext.Current.CancellationToken
        );
}
