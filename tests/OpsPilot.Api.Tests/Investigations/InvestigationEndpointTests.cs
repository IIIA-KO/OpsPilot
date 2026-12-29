using System.Net;
using System.Text;
using System.Text.Json;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class InvestigationEndpointTests : IClassFixture<InvestigationApiFactory>
{
    private static readonly Guid Alice = InvestigationApiFactory.Alice;
    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;
    private static readonly Guid WorkspaceTwo = InvestigationApiFactory.WorkspaceTwo;

    private readonly InvestigationApiFactory _factory;

    public InvestigationEndpointTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Create_ShouldReturnPendingInvestigationWithStatusUrl()
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await ApiJson.CreateAsync(client, WorkspaceOne);
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Guid id = body.GetProperty("id").GetGuid();
        string statusUrl = $"/api/v1/workspaces/{WorkspaceOne}/investigations/{id}";
        Assert.Equal(statusUrl, body.GetProperty("statusUrl").GetString());
        Assert.Equal(statusUrl, response.Headers.Location?.OriginalString);
        Assert.Equal("pending", body.GetProperty("status").GetString());
        Assert.Equal("High API latency", body.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Get_ShouldReturnInvestigationWithoutInternalFields_WhenCreated()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne);

        using HttpResponseMessage response = await client.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations/{id}",
            TestContext.Current.CancellationToken
        );
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Equal(WorkspaceOne, body.GetProperty("workspaceId").GetGuid());
        Assert.Equal("pending", body.GetProperty("status").GetString());
        Assert.Equal(ApiJson.To.AddHours(-1), body.GetProperty("timeRange").GetProperty("from").GetDateTimeOffset());
        Assert.Equal(ApiJson.To, body.GetProperty("timeRange").GetProperty("to").GetDateTimeOffset());
        Assert.Equal(
            [
                "id", "workspaceId", "createdByUserId", "title", "description", "impact", "status", "timeRange", "context",
                "integrationIds", "createdAt",
                "startedAt", "completedAt", "failure", "cancellationRequested",
            ],
            body.EnumerateObject().Select(p => p.Name)
        );
    }

    [Theory]
    [InlineData("payment-api", "payment-api")]
    [InlineData(" payment-api ", "payment-api")]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public async Task Create_ShouldStoreServiceName(string? given, string? expected)
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne, WithContext(new { serviceName = given }));

        JsonElement context = (await ApiJson.GetAsync(client, WorkspaceOne, id)).GetProperty("context");

        Assert.Equal(
            expected,
            context.ValueKind == JsonValueKind.Null ? null : context.GetProperty("serviceName").GetString()
        );
    }

    [Theory]
    [InlineData("pay\nment", "Investigations.InvalidServiceName")]
    [InlineData(null, "Investigations.ServiceNameTooLong")]
    public async Task Create_ShouldReturnValidationProblem_WhenServiceNameIsInvalid(string? serviceName, string code)
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await ApiJson.CreateAsync(
            client,
            WorkspaceOne,
            WithContext(new { serviceName = serviceName ?? new string('a', 201) })
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(code, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    private static object WithContext(object context) =>
        new
        {
            title = "High API latency",
            timeRange = new { from = ApiJson.To.AddHours(-1), to = ApiJson.To },
            integrationIds = new[] { TestIntegrations.IdFor(WorkspaceOne) },
            context,
        };

    [Fact]
    public async Task List_ShouldReturnMatchingInvestigationsWithPagingMetadata()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        string marker = Guid.NewGuid().ToString("N");
        Guid first = await ApiJson.CreateIdAsync(client, WorkspaceOne, ApiJson.CreateRequest($"{marker} alpha"));
        Guid second = await ApiJson.CreateIdAsync(client, WorkspaceOne, ApiJson.CreateRequest($"{marker} beta"));

        using HttpResponseMessage response = await client.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations?search={marker}&status=pending&sortBy=title&sortOrder=asc&page=1&pageSize=1",
            TestContext.Current.CancellationToken
        );
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, body.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, body.GetProperty("page").GetInt32());
        Assert.Equal(1, body.GetProperty("pageSize").GetInt32());
        JsonElement item = Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal(first, item.GetProperty("id").GetGuid());
        Assert.NotEqual(first, second);
        Assert.False(item.TryGetProperty("workspaceId", out _));
    }

    [Fact]
    public async Task List_ShouldAcceptPublicStatusValues_WhenFilteringByStatus()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        string marker = Guid.NewGuid().ToString("N");
        await ApiJson.CreateIdAsync(client, WorkspaceOne, ApiJson.CreateRequest(marker));

        using HttpResponseMessage running = await client.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations?search={marker}&status=running",
            TestContext.Current.CancellationToken
        );

        Assert.Equal(0, (await ApiJson.ReadAsync(running)).GetProperty("totalCount").GetInt32());
    }

    [Theory]
    [InlineData("status=queued", "General.InvalidStatus")]
    [InlineData("sortBy=workspaceId", "General.InvalidSortField")]
    [InlineData("sortOrder=sideways", "General.InvalidSortOrder")]
    [InlineData("pageSize=101", "General.InvalidPageSize")]
    [InlineData("page=0", "General.InvalidPage")]
    public async Task List_ShouldReturnBadRequest_WhenQueryValuesAreUnsupported(string query, string expectedCode)
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await client.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations?{query}",
            TestContext.Current.CancellationToken
        );
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("General.Validation", body.GetProperty("code").GetString());
        Assert.Equal(expectedCode, Assert.Single(body.GetProperty("errors").EnumerateArray()).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(0, "Investigations.InvalidTimeRange")]
    [InlineData(-60, "Investigations.InvalidTimeRange")]
    [InlineData(25 * 60, "Investigations.TimeRangeTooLong")]
    public async Task Create_ShouldReturnBadRequest_WhenTimeRangeIsInvalid(int minutesBeforeEnd, string expectedCode)
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await ApiJson.CreateAsync(
            client,
            WorkspaceOne,
            ApiJson.CreateRequest(from: ApiJson.To.AddMinutes(-minutesBeforeEnd))
        );
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(expectedCode, Assert.Single(body.GetProperty("errors").EnumerateArray()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_ShouldReportEveryError_WhenTitleTimeRangeAndIntegrationsAreMissing()
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await ApiJson.CreateAsync(client, WorkspaceOne, new { title = " " });
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ["Investigations.TitleRequired", "Investigations.TimeRangeRequired", "Investigations.IntegrationsRequired"],
            body.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString())
        );
    }

    [Fact]
    public async Task Create_ShouldReturnBadRequest_WhenJsonIsMalformed()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        using var content = new StringContent("{\"title\": ", Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.PostAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations",
            content,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("General.BadRequest", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Viewer_ShouldReadButNotCreate()
    {
        using HttpClient alice = this._factory.ClientFor(Alice);
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);
        Guid id = await ApiJson.CreateIdAsync(alice, WorkspaceOne);

        using HttpResponseMessage create = await ApiJson.CreateAsync(viewer, WorkspaceOne);
        using HttpResponseMessage get = await viewer.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations/{id}",
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal("Workspaces.AccessDenied", (await ApiJson.ReadAsync(create)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
    }

    public static TheoryData<string, string> Endpoints() =>
        new()
        {
            { "POST", "/api/v1/workspaces/{0}/investigations" },
            { "GET", "/api/v1/workspaces/{0}/investigations" },
            { "GET", "/api/v1/workspaces/{0}/investigations/{1}" },
            { "POST", "/api/v1/workspaces/{0}/investigations/{1}/cancel" },
            { "POST", "/api/v1/workspaces/{0}/investigations/{1}/retry" },
        };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Request_ShouldReturnUnauthorizedProblem_WhenUnauthenticated(string method, string template)
    {
        using HttpClient client = this._factory.CreateClient();

        using HttpResponseMessage response = await SendAsync(client, method, template, WorkspaceOne, Guid.NewGuid());

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Request_ShouldReturnUnauthorized_WhenCookieIsForged(string method, string template)
    {
        using HttpClient client = this._factory.CreateClient();
        client.DefaultRequestHeaders.Add("Cookie", $"{Browser.AuthCookie}=not-a-protected-ticket");

        using HttpResponseMessage response = await SendAsync(client, method, template, WorkspaceOne, Guid.NewGuid());

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Request_ShouldReturnNotFound_WhenUserIsNotWorkspaceMember(string method, string template)
    {
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        Guid bobsInvestigation = await ApiJson.CreateIdAsync(bob, WorkspaceTwo);
        using HttpClient alice = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await SendAsync(alice, method, template, WorkspaceTwo, bobsInvestigation);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Workspaces.NotFound");
    }

    [Fact]
    public async Task Get_ShouldReturnNotFound_WhenInvestigationBelongsToAnotherWorkspace()
    {
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        Guid bobsInvestigation = await ApiJson.CreateIdAsync(bob, WorkspaceTwo);
        using HttpClient alice = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await alice.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations/{bobsInvestigation}",
            TestContext.Current.CancellationToken
        );

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Investigations.NotFound");
    }

    [Fact]
    public async Task List_ShouldExcludeInvestigationsOfOtherWorkspaces()
    {
        string marker = Guid.NewGuid().ToString("N");
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        await ApiJson.CreateIdAsync(bob, WorkspaceTwo, ApiJson.CreateRequest(marker, workspaceId: WorkspaceTwo));
        using HttpClient alice = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await alice.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations?search={marker}",
            TestContext.Current.CancellationToken
        );

        Assert.Equal(0, (await ApiJson.ReadAsync(response)).GetProperty("totalCount").GetInt32());
    }

    private static Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        string method,
        string template,
        Guid workspaceId,
        Guid investigationId
    )
    {
        string path = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, workspaceId, investigationId);

        if (method != "POST")
        {
            return client.GetAsync(path, TestContext.Current.CancellationToken);
        }

        return template.EndsWith("/investigations", StringComparison.Ordinal)
            ? ApiJson.CreateAsync(client, workspaceId)
            : client.PostAsync(path, null, TestContext.Current.CancellationToken);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        JsonElement body = await ApiJson.ReadAsync(response);
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("traceId").GetString()));
    }
}
