using System.Net;
using System.Text.Json;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Integrations;

public sealed class IntegrationEndpointTests : IClassFixture<IntegrationApiFactory>
{
    private const string Healthy =
        """{"status":"success","data":{"resultType":"vector","result":[{"metric":{},"value":[1766239200,"1"]}]}}""";

    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;
    private static readonly Guid WorkspaceTwo = InvestigationApiFactory.WorkspaceTwo;

    private readonly IntegrationApiFactory _factory;

    public IntegrationEndpointTests(IntegrationApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData(WorkspaceRole.Owner)]
    [InlineData(WorkspaceRole.Admin)]
    public async Task Create_ShouldReturnPendingIntegrationWithoutAddressOrSecret(WorkspaceRole role)
    {
        using HttpClient client = await this._factory.ManagerAsync(role);

        using HttpResponseMessage response = await CreateAsync(client, "https://prometheus.example.com/prom/");
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Guid id = body.GetProperty("id").GetGuid();
        Assert.Equal(Url(id), response.Headers.Location?.OriginalString);
        Assert.Equal(
            ["id", "name", "provider", "status", "authenticationConfigured", "lastValidatedAt", "createdAt"],
            body.EnumerateObject().Select(x => x.Name)
        );
        Assert.Equal("prometheus", body.GetProperty("provider").GetString());
        Assert.Equal("pending", body.GetProperty("status").GetString());
        Assert.True(body.GetProperty("authenticationConfigured").GetBoolean());

        JsonElement details = await GetAsync(client, id);
        Assert.Equal("https://prometheus.example.com/prom", details.GetProperty("configuration").GetProperty("baseUrl").GetString());
        Assert.Equal(30, details.GetProperty("configuration").GetProperty("timeoutSeconds").GetInt32());
        Assert.Equal("service", details.GetProperty("configuration").GetProperty("serviceLabel").GetString());
    }

    [Theory]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Viewer)]
    public async Task EveryManagementEndpoint_ShouldReturnForbidden_WhenUserIsNotOwnerOrAdmin(WorkspaceRole role)
    {
        using HttpClient client = await this._factory.ManagerAsync(role);

        await AssertEveryEndpointAsync(client, WorkspaceOne, HttpStatusCode.Forbidden);

        using HttpResponseMessage list = await client.GetAsync(ListUrl(WorkspaceOne), TestContext.Current.CancellationToken);
        string body = await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains("Seeded Prometheus", body, StringComparison.Ordinal);
        Assert.DoesNotContain("prometheus.test.invalid", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EveryEndpoint_ShouldReturnNotFound_WhenWorkspaceIsForeign()
    {
        using HttpClient client = await this._factory.ManagerAsync();

        await AssertEveryEndpointAsync(client, WorkspaceTwo, HttpStatusCode.NotFound);

        using HttpResponseMessage list = await client.GetAsync(ListUrl(WorkspaceTwo), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
    }

    [Fact]
    public async Task EveryEndpoint_ShouldReturnUnauthorized_WhenAnonymous()
    {
        using var browser = new Browser(this._factory);
        await browser.RefreshTokenAsync();
        string item = Url(TestIntegrations.IdFor(WorkspaceOne));

        foreach ((HttpMethod method, string url) in new[]
        {
            (HttpMethod.Get, ListUrl(WorkspaceOne)), (HttpMethod.Post, ListUrl(WorkspaceOne)), (HttpMethod.Get, item),
            (HttpMethod.Put, item), (HttpMethod.Delete, item), (HttpMethod.Put, $"{item}/credentials"),
            (HttpMethod.Post, $"{item}/test"), (HttpMethod.Post, $"{item}/enable"), (HttpMethod.Post, $"{item}/disable"),
        })
        {
            using HttpResponseMessage response = await browser.SendAsync(method, url, token: browser.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task IntegrationOfAnotherWorkspace_ShouldLookLikeAnUnknownOne()
    {
        using HttpClient client = await this._factory.ManagerAsync();

        foreach (Guid id in new[] { TestIntegrations.IdFor(WorkspaceTwo), Guid.NewGuid() })
        {
            foreach (HttpRequestMessage request in ItemRequests(WorkspaceOne, id))
            {
                using (request)
                {
                    using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                    Assert.Equal("Integrations.NotFound", await CodeAsync(response));
                }
            }
        }

        Assert.Equal(1L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM integrations WHERE id = $1 AND status = 'Pending'",
            TestIntegrations.IdFor(WorkspaceTwo)
        ));
    }

    [Theory]
    [InlineData("http://127.0.0.1:9090", "Integrations.EndpointNotAllowed")]
    [InlineData("http://169.254.169.254/latest", "Integrations.EndpointNotAllowed")]
    [InlineData("http://192.168.1.10", "Integrations.EndpointNotAllowed")]
    [InlineData("file:///etc/passwd", "Integrations.InvalidBaseUrl")]
    [InlineData("https://user:secret@example.com", "Integrations.InvalidBaseUrl")]
    public async Task Create_ShouldReturnBadRequest_WhenAddressIsNotAllowed(string url, string code)
    {
        using HttpClient client = await this._factory.ManagerAsync();

        using HttpResponseMessage response = await CreateAsync(client, url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_ShouldAcceptPrivateAddress_WhenOperatorAllowsTheNetwork()
    {
        using HttpClient client = await this._factory.ManagerAsync();

        using HttpResponseMessage response = await CreateAsync(client, "http://10.1.2.3:9090");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Create_ShouldReturnEveryError_WhenBodyIsEmpty()
    {
        using HttpClient client = await this._factory.ManagerAsync();

        using HttpResponseMessage response =
            await client.PostAsJsonAsync(ListUrl(WorkspaceOne), new { }, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        string[] codes = ["InvalidProvider", "NameRequired", "InvalidBaseUrl"];
        Assert.All(
            codes,
            code => Assert.Contains($"Integrations.{code}", body, StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task CreateAndRename_ShouldReturnConflict_WhenNameIsTaken()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        string name = $"Taken {Guid.NewGuid()}";
        await CreateIdAsync(client, "https://one.example.com", name);
        Guid other = await CreateIdAsync(client, "https://two.example.com");

        using HttpResponseMessage created = await CreateAsync(client, "https://three.example.com", name);
        using HttpResponseMessage renamed = await UpdateAsync(client, other, "https://two.example.com", name);

        Assert.Equal(HttpStatusCode.Conflict, created.StatusCode);
        Assert.Equal("Integrations.NameTaken", await CodeAsync(created));
        Assert.Equal(HttpStatusCode.Conflict, renamed.StatusCode);
        Assert.Equal("Integrations.NameTaken", await CodeAsync(renamed));
    }

    [Fact]
    public async Task Update_ShouldNeedNewCredentials_WhenOriginChanges()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        string name = $"Moved {Guid.NewGuid()}";
        Guid id = await CreateIdAsync(client, "https://old.example.com", name);

        using HttpResponseMessage rejected = await UpdateAsync(client, id, "https://attacker.example.com", name);
        JsonElement unchanged = await GetAsync(client, id);
        using HttpResponseMessage accepted = await UpdateAsync(
            client,
            id,
            "https://new.example.com",
            name,
            new { type = "basic", userName = "reader", password = "replacement" }
        );

        Assert.Equal("Integrations.CredentialsRequired", await CodeAsync(rejected));
        Assert.Equal("https://old.example.com", unchanged.GetProperty("configuration").GetProperty("baseUrl").GetString());
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.True((await GetAsync(client, id)).GetProperty("authenticationConfigured").GetBoolean());
    }

    [Fact]
    public async Task Update_ShouldRemoveCredentials_WhenTypeIsNone()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        string name = $"Open {Guid.NewGuid()}";
        Guid id = await CreateIdAsync(client, "https://old.example.com", name);

        using HttpResponseMessage response =
            await UpdateAsync(client, id, "https://new.example.com", name, new { type = "none" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await ApiJson.ReadAsync(response)).GetProperty("authenticationConfigured").GetBoolean());
    }

    [Fact]
    public async Task Test_ShouldUseStoredCredentialsAndMarkIntegrationActive()
    {
        await using var stub = new ProviderStub(ProviderStub.Json(Healthy));
        using HttpClient client = await this._factory.ManagerAsync();
        Guid id = await CreateIdAsync(client, Local(stub), token: "first-token");
        using HttpResponseMessage replaced = await client.PutAsJsonAsync(
            $"{Url(id)}/credentials",
            new { type = "bearerToken", value = "second-token" },
            TestContext.Current.CancellationToken
        );

        JsonElement result = await TestAsync(client, id);
        JsonElement details = await GetAsync(client, id);

        Assert.Equal(HttpStatusCode.NoContent, replaced.StatusCode);
        Assert.Equal("successful", result.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("errorCode").ValueKind);
        Assert.Contains("Authorization: Bearer second-token", Assert.Single(stub.Requests), StringComparison.Ordinal);
        Assert.Equal("active", details.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, details.GetProperty("lastValidatedAt").ValueKind);
    }

    [Fact]
    public async Task Test_ShouldUseTheRightCredentials_WhenAddressChanges()
    {
        await using var before = new ProviderStub(ProviderStub.Json(Healthy));
        await using var after = new ProviderStub(ProviderStub.Json(Healthy));
        using HttpClient client = await this._factory.ManagerAsync();
        string name = $"Moved {Guid.NewGuid()}";
        Guid id = await CreateIdAsync(client, Local(before), name, "first-token");

        using HttpResponseMessage newPath = await UpdateAsync(client, id, $"{Local(before)}/prefix", $"{name} 2");
        JsonElement samePlace = await TestAsync(client, id);
        using HttpResponseMessage newOrigin = await UpdateAsync(
            client,
            id,
            Local(after),
            name,
            new { type = "bearerToken", value = "second-token" }
        );
        JsonElement moved = await TestAsync(client, id);

        Assert.Equal(HttpStatusCode.OK, newPath.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newOrigin.StatusCode);
        Assert.Equal("successful", samePlace.GetProperty("status").GetString());
        Assert.Equal("successful", moved.GetProperty("status").GetString());
        Assert.Contains("Authorization: Bearer first-token", Assert.Single(before.Requests), StringComparison.Ordinal);
        Assert.Contains("Authorization: Bearer second-token", Assert.Single(after.Requests), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(401, "Integrations.Unauthorized")]
    [InlineData(503, "Integrations.Unavailable")]
    [InlineData(404, "Integrations.InvalidResponse")]
    public async Task Test_ShouldReportUsefulErrorAndMarkIntegration_WhenProviderFails(int status, string code)
    {
        await using var stub = new ProviderStub(ProviderStub.Json("""{"error":"provider-internal-detail"}""", status));
        using HttpClient client = await this._factory.ManagerAsync();
        Guid id = await CreateIdAsync(client, Local(stub));

        JsonElement result = await TestAsync(client, id);

        Assert.Equal("failed", result.GetProperty("status").GetString());
        Assert.Equal(code, result.GetProperty("errorCode").GetString());
        Assert.DoesNotContain("provider-internal-detail", result.GetRawText(), StringComparison.Ordinal);
        Assert.Equal("error", (await GetAsync(client, id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Test_ShouldNotStoreResult_WhenIntegrationChangesMeanwhile()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        Guid id = Guid.Empty;
        await using var stub = new ProviderStub(async (request, connection, cancellationToken) =>
        {
            await this._factory.ExecuteAsync("UPDATE integrations SET status = 'Disabled' WHERE id = $1", id);
            await ProviderStub.Json(Healthy)(request, connection, cancellationToken);
        });
        id = await CreateIdAsync(client, Local(stub));

        JsonElement result = await TestAsync(client, id);

        Assert.Equal("successful", result.GetProperty("status").GetString());
        Assert.Equal("disabled", (await GetAsync(client, id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task DisabledIntegration_ShouldKeepCredentialsAndRejectTestsAndInvestigations()
    {
        await using var stub = new ProviderStub(ProviderStub.Json(Healthy));
        using HttpClient client = await this._factory.ManagerAsync();
        Guid id = await CreateIdAsync(client, Local(stub));

        using HttpResponseMessage disabled = await PostAsync(client, $"{Url(id)}/disable");
        using HttpResponseMessage test = await PostAsync(client, $"{Url(id)}/test");
        using HttpResponseMessage investigation = await ApiJson.CreateAsync(client, WorkspaceOne, Investigation(id));
        JsonElement whileDisabled = await GetAsync(client, id);
        using HttpResponseMessage enabled = await PostAsync(client, $"{Url(id)}/enable");

        Assert.Equal("disabled", (await ApiJson.ReadAsync(disabled)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, test.StatusCode);
        Assert.Equal("Integrations.Disabled", await CodeAsync(test));
        Assert.False(investigation.IsSuccessStatusCode);
        Assert.Empty(stub.Requests);
        Assert.True(whileDisabled.GetProperty("authenticationConfigured").GetBoolean());
        Assert.Equal("pending", (await ApiJson.ReadAsync(enabled)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Delete_ShouldRemoveUnusedIntegration()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        Guid id = await CreateIdAsync(client, "https://unused.example.com");

        using HttpResponseMessage response = await client.DeleteAsync(Url(id), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0L, await this._factory.ScalarAsync<long>("SELECT count(*) FROM integrations WHERE id = $1", id));
    }

    [Fact]
    public async Task Delete_ShouldKeepOnlyAnUnusableRow_WhenAnInvestigationUsesIt()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        string name = $"Used {Guid.NewGuid()}";
        Guid id = await CreateIdAsync(client, "https://used.example.com", name);
        Guid investigationId = await ApiJson.CreateIdAsync(client, WorkspaceOne, Investigation(id));

        using HttpResponseMessage response = await client.DeleteAsync(Url(id), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM integrations WHERE id = $1 AND deleted_at IS NOT NULL AND encrypted_credentials IS NULL",
            id
        ));
        using HttpResponseMessage enabled = await PostAsync(client, $"{Url(id)}/enable");
        using HttpResponseMessage reused = await ApiJson.CreateAsync(client, WorkspaceOne, Investigation(id));
        string list = await client.GetStringAsync(ListUrl(WorkspaceOne), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, enabled.StatusCode);
        Assert.False(reused.IsSuccessStatusCode);
        Assert.DoesNotContain(id.ToString(), list, StringComparison.Ordinal);
        await CreateIdAsync(client, "https://used.example.com", name);
        JsonElement investigation = await ApiJson.GetAsync(client, WorkspaceOne, investigationId);
        Assert.Equal(id, Assert.Single(investigation.GetProperty("integrationIds").EnumerateArray()).GetGuid());
    }

    [Fact]
    public async Task CreateInvestigation_ShouldReturnSameError_WhenIntegrationIsForeignOrUnknown()
    {
        using HttpClient client = await this._factory.ManagerAsync();

        using HttpResponseMessage foreign =
            await ApiJson.CreateAsync(client, WorkspaceOne, Investigation(TestIntegrations.IdFor(WorkspaceTwo)));
        using HttpResponseMessage unknown = await ApiJson.CreateAsync(client, WorkspaceOne, Investigation(Guid.NewGuid()));

        Assert.False(foreign.IsSuccessStatusCode);
        Assert.Equal(foreign.StatusCode, unknown.StatusCode);
        Assert.Equal(await CodeAsync(foreign), await CodeAsync(unknown));
    }

    [Fact]
    public async Task Secrets_ShouldAppearInNoResponseLogOrColumn()
    {
        const string Token = "sentinel-bearer-value";
        const string Password = "sentinel-basic-password";
        await using var stub = new ProviderStub(ProviderStub.Json($"{{\"error\":\"{Token}\"}}", 401));
        using HttpClient client = await this._factory.ManagerAsync();
        List<string> bodies = [];

        async Task RecordAsync(Task<HttpResponseMessage> request)
        {
            using HttpResponseMessage response = await request;
            bodies.Add(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        Guid id = await CreateIdAsync(client, Local(stub), token: Token);
        await RecordAsync(PostAsync(client, $"{Url(id)}/test"));
        await RecordAsync(client.GetAsync(Url(id), TestContext.Current.CancellationToken));
        await RecordAsync(client.GetAsync(ListUrl(WorkspaceOne), TestContext.Current.CancellationToken));
        await RecordAsync(client.PutAsJsonAsync(
            $"{Url(id)}/credentials",
            new { type = "basic", userName = "reader", password = Password },
            TestContext.Current.CancellationToken
        ));
        await RecordAsync(client.PutAsJsonAsync(
            $"{Url(id)}/credentials",
            new { type = "basic", userName = "bad:name", password = Password },
            TestContext.Current.CancellationToken
        ));
        await RecordAsync(PostAsync(client, $"{Url(id)}/test"));

        Assert.Contains(Token, stub.Requests.First(), StringComparison.Ordinal);
        string rows = await this._factory.ScalarAsync<string>(
            """
            SELECT coalesce(string_agg(i::text, ' '), '') || (SELECT string_agg(a::text, ' ') FROM audit_events a)
                || (SELECT string_agg(encode(encrypted_credentials, 'escape'), ' ')
                    FROM integrations WHERE encrypted_credentials IS NOT NULL)
            FROM integrations i
            """
        );
        string logs = this._factory.Logs.Text;
        Assert.Contains("Integration.CredentialsReplaced", rows, StringComparison.Ordinal);
        Assert.Contains("Integrations.Unauthorized", logs, StringComparison.Ordinal);
        string[] secrets = [Token, Password];
        Assert.All(secrets, secret =>
        {
            Assert.All(bodies, body => Assert.DoesNotContain(secret, body, StringComparison.Ordinal));
            Assert.DoesNotContain(secret, rows, StringComparison.Ordinal);
            Assert.DoesNotContain(secret, logs, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task EveryChange_ShouldBeAudited()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        string name = $"Audited {Guid.NewGuid()}";
        Guid id = await CreateIdAsync(client, "https://audited.example.com", name);
        (await UpdateAsync(client, id, "https://audited.example.com/prom", name)).Dispose();
        (await PostAsync(client, $"{Url(id)}/disable")).Dispose();
        (await PostAsync(client, $"{Url(id)}/disable")).Dispose();
        (await PostAsync(client, $"{Url(id)}/enable")).Dispose();
        (await client.DeleteAsync(Url(id), TestContext.Current.CancellationToken)).Dispose();

        string actions = await this._factory.ScalarAsync<string>(
            "SELECT string_agg(action, ',' ORDER BY created_at, id) FROM audit_events WHERE resource_id = $1",
            id
        );

        Assert.Equal(
            "Integration.Created,Integration.Updated,Integration.Disabled,Integration.Enabled,Integration.Deleted",
            actions
        );
    }

    private static string ListUrl(Guid workspaceId) => $"/api/v1/workspaces/{workspaceId}/integrations";

    private static string Url(Guid id) => $"{ListUrl(WorkspaceOne)}/{id}";

    // A host name, because an address written in the URL is checked against the real policy.
    private static string Local(ProviderStub stub) => $"http://localhost:{stub.Port}";

    private static object Investigation(Guid integrationId) =>
        new
        {
            title = "High API latency",
            timeRange = new { from = ApiJson.To.AddHours(-1), to = ApiJson.To },
            integrationIds = new[] { integrationId },
        };

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url) =>
        client.PostAsync(url, null, TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> CreateAsync(
        HttpClient client,
        string baseUrl,
        string? name = null,
        string token = "token"
    ) =>
        client.PostAsJsonAsync(
            ListUrl(WorkspaceOne),
            new
            {
                name = name ?? $"Prometheus {Guid.NewGuid()}",
                provider = "prometheus",
                configuration = new { baseUrl },
                credentials = new { type = "bearerToken", value = token },
            },
            TestContext.Current.CancellationToken
        );

    private static async Task<Guid> CreateIdAsync(
        HttpClient client,
        string baseUrl,
        string? name = null,
        string token = "token"
    )
    {
        using HttpResponseMessage response = await CreateAsync(client, baseUrl, name, token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await ApiJson.ReadAsync(response)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> UpdateAsync(
        HttpClient client,
        Guid id,
        string baseUrl,
        string name,
        object? credentials = null
    ) =>
        client.PutAsJsonAsync(
            Url(id),
            new { name, configuration = new { baseUrl }, credentials },
            TestContext.Current.CancellationToken
        );

    private static async Task<JsonElement> GetAsync(HttpClient client, Guid id)
    {
        using HttpResponseMessage response = await client.GetAsync(Url(id), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ApiJson.ReadAsync(response);
    }

    private static async Task<JsonElement> TestAsync(HttpClient client, Guid id)
    {
        using HttpResponseMessage response = await PostAsync(client, $"{Url(id)}/test");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await ApiJson.ReadAsync(response);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await ApiJson.ReadAsync(response)).GetProperty("code").GetString();

    private static IEnumerable<HttpRequestMessage> ItemRequests(Guid workspaceId, Guid id)
    {
        string item = $"{ListUrl(workspaceId)}/{id}";
        yield return new HttpRequestMessage(HttpMethod.Get, item);
        yield return new HttpRequestMessage(HttpMethod.Put, item)
        {
            Content = JsonContent.Create(new { name = "Name", configuration = new { baseUrl = "https://example.com" } }),
        };
        yield return new HttpRequestMessage(HttpMethod.Put, $"{item}/credentials")
        {
            Content = JsonContent.Create(new { type = "none" }),
        };
        yield return new HttpRequestMessage(HttpMethod.Post, $"{item}/test");
        yield return new HttpRequestMessage(HttpMethod.Post, $"{item}/enable");
        yield return new HttpRequestMessage(HttpMethod.Post, $"{item}/disable");
        yield return new HttpRequestMessage(HttpMethod.Delete, item);
    }

    private static async Task AssertEveryEndpointAsync(HttpClient client, Guid workspaceId, HttpStatusCode expected)
    {
        var create = new HttpRequestMessage(HttpMethod.Post, ListUrl(workspaceId)) { Content = JsonContent.Create(new { }) };
        foreach (HttpRequestMessage request in ItemRequests(workspaceId, TestIntegrations.IdFor(workspaceId)).Append(create))
        {
            using (request)
            {
                using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                Assert.Equal(expected, response.StatusCode);
            }
        }
    }
}

public sealed class IntegrationLimitTests : IClassFixture<LimitedIntegrationApiFactory>
{
    private static readonly string Url = $"/api/v1/workspaces/{InvestigationApiFactory.WorkspaceOne}/integrations";

    private readonly LimitedIntegrationApiFactory _factory;

    public IntegrationLimitTests(LimitedIntegrationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Create_ShouldEnforceKeyCountAndRate()
    {
        using HttpClient client = await this._factory.ManagerAsync();

        using HttpResponseMessage withoutKey = await CreateAsync(client, new { type = "bearerToken", value = "token" });
        using HttpResponseMessage second = await CreateAsync(client, null);
        using HttpResponseMessage third = await CreateAsync(client, null);
        using HttpResponseMessage limited = await CreateAsync(client, null);

        Assert.Equal("Integrations.EncryptionNotConfigured", (await ApiJson.ReadAsync(withoutKey)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal("Integrations.LimitReached", (await ApiJson.ReadAsync(third)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    public async Task Test_ShouldHaveALimitOfItsOwn()
    {
        using HttpClient client = await this._factory.ManagerAsync();
        string url = $"{Url}/{Guid.NewGuid()}/test";
        for (int i = 0; i < 3; i++)
        {
            using HttpResponseMessage allowed = await client.PostAsync(url, null, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, allowed.StatusCode);
        }

        using HttpResponseMessage limited = await client.PostAsync(url, null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, object? credentials) =>
        client.PostAsJsonAsync(
            Url,
            new
            {
                name = $"Loki {Guid.NewGuid()}",
                provider = "loki",
                configuration = new { baseUrl = "https://loki.example.com" },
                credentials,
            },
            TestContext.Current.CancellationToken
        );
}
