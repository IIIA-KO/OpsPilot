using System.Net;
using System.Text;
using System.Text.Json;
using OpsPilot.Api.Tests.Infrastructure;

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
    public async Task Create_accepts_the_investigation_as_pending_with_a_status_url()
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
    public async Task Created_investigation_can_be_retrieved_without_internal_fields()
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
            ["id", "workspaceId", "title", "description", "status", "timeRange", "createdAt", "startedAt", "completedAt"],
            body.EnumerateObject().Select(p => p.Name)
        );
    }

    [Fact]
    public async Task List_returns_matching_investigations_with_paging_metadata()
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
    public async Task List_status_filter_uses_public_status_values()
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
    public async Task List_rejects_unsupported_query_values(string query, string expectedCode)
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
    public async Task Create_rejects_invalid_time_ranges(int minutesBeforeEnd, string expectedCode)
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
    public async Task Create_reports_missing_title_and_time_range_together()
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await ApiJson.CreateAsync(client, WorkspaceOne, new { title = " " });
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            ["Investigations.TitleRequired", "Investigations.TimeRangeRequired"],
            body.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("code").GetString())
        );
    }

    [Fact]
    public async Task Malformed_json_is_a_bad_request_problem_not_a_server_error()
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
    public async Task Viewer_can_read_but_cannot_create()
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
        };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Unauthenticated_request_gets_401_problem(string method, string template)
    {
        using HttpClient client = this._factory.CreateClient();

        using HttpResponseMessage response = await SendAsync(client, method, template, WorkspaceOne, Guid.NewGuid());

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Unknown_development_user_gets_401(string method, string template)
    {
        using HttpClient client = this._factory.ClientFor(Guid.NewGuid());

        using HttpResponseMessage response = await SendAsync(client, method, template, WorkspaceOne, Guid.NewGuid());

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "General.Unauthorized");
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Workspace_the_user_is_not_a_member_of_is_not_found(string method, string template)
    {
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        Guid bobsInvestigation = await ApiJson.CreateIdAsync(bob, WorkspaceTwo);
        using HttpClient alice = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await SendAsync(alice, method, template, WorkspaceTwo, bobsInvestigation);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Workspaces.NotFound");
    }

    [Fact]
    public async Task Investigation_from_another_workspace_is_not_found_under_the_members_workspace()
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
    public async Task List_never_includes_another_workspaces_investigations()
    {
        string marker = Guid.NewGuid().ToString("N");
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        await ApiJson.CreateIdAsync(bob, WorkspaceTwo, ApiJson.CreateRequest(marker));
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

        return method == "POST"
            ? ApiJson.CreateAsync(client, workspaceId)
            : client.GetAsync(path, TestContext.Current.CancellationToken);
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
