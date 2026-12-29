using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class IdempotencyAndInputTests : IClassFixture<InvestigationApiFactory>
{
    private const string Header = "Idempotency-Key";

    private static readonly Guid Alice = InvestigationApiFactory.Alice;
    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;

    private readonly InvestigationApiFactory _factory;

    public IdempotencyAndInputTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Create_ShouldReturnOriginalInvestigationWithCurrentStatus_WhenKeyIsRepeated()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        string key = Guid.NewGuid().ToString();
        string marker = Guid.NewGuid().ToString("N");
        object request = ApiJson.CreateRequest(marker);

        using HttpResponseMessage first = await CreateAsync(client, request, key);
        Guid id = (await ApiJson.ReadAsync(first)).GetProperty("id").GetGuid();
        await this._factory.StartAsync(id);
        using HttpResponseMessage replay = await CreateAsync(client, request, key);
        JsonElement body = await ApiJson.ReadAsync(replay);

        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Equal("running", body.GetProperty("status").GetString());
        Assert.Equal(first.Headers.Location, replay.Headers.Location);
        Assert.Equal(1L, await this.CountAsync(marker));
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenKeyIsReusedWithDifferentBody()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        string key = Guid.NewGuid().ToString();

        using HttpResponseMessage first = await CreateAsync(client, ApiJson.CreateRequest("one"), key);
        using HttpResponseMessage second = await CreateAsync(client, ApiJson.CreateRequest("two"), key);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("Idempotency.KeyReused", (await ApiJson.ReadAsync(second)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenKeyIsReusedWithDifferentImpact()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        string key = Guid.NewGuid().ToString();

        using HttpResponseMessage first = await CreateAsync(client, ApiJson.CreateRequest(impact: "Customers cannot pay"), key);
        using HttpResponseMessage second = await CreateAsync(client, ApiJson.CreateRequest(impact: "Pages are slow"), key);

        Guid id = (await ApiJson.ReadAsync(first)).GetProperty("id").GetGuid();
        JsonElement created = await ApiJson.GetAsync(client, InvestigationApiFactory.WorkspaceOne, id);
        Assert.Equal("Customers cannot pay", created.GetProperty("impact").GetString());
        Assert.Equal("Idempotency.KeyReused", (await ApiJson.ReadAsync(second)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenKeyIsReusedWithDifferentServiceName()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        string key = Guid.NewGuid().ToString();

        using HttpResponseMessage first = await CreateAsync(client, ApiJson.CreateRequest(serviceName: "api"), key);
        using HttpResponseMessage second = await CreateAsync(client, ApiJson.CreateRequest(serviceName: "db"), key);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("Idempotency.KeyReused", (await ApiJson.ReadAsync(second)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_ShouldReturnOwnInvestigation_WhenAnotherUserUsedSameKey()
    {
        using HttpClient alice = this._factory.ClientFor(Alice);
        using HttpClient mia = this._factory.ClientFor(InvestigationApiFactory.Mia);
        string key = Guid.NewGuid().ToString();

        using HttpResponseMessage first = await CreateAsync(alice, ApiJson.CreateRequest(), key);
        using HttpResponseMessage second = await CreateAsync(mia, ApiJson.CreateRequest(), key);

        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.NotEqual(
            (await ApiJson.ReadAsync(first)).GetProperty("id").GetGuid(),
            (await ApiJson.ReadAsync(second)).GetProperty("id").GetGuid()
        );
    }

    public static TheoryData<string[]> InvalidKeys() =>
        new()
        {
            (string[])[new string('k', 256)],
            (string[])["tab\there"],
            (string[])["first", "second"],
        };

    [Theory]
    [MemberData(nameof(InvalidKeys))]
    public async Task Create_ShouldReturnBadRequestAndCreateNothing_WhenKeyIsInvalid(string[] values)
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        string marker = Guid.NewGuid().ToString("N");

        using HttpResponseMessage response = await CreateAsync(client, ApiJson.CreateRequest(marker), values);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Idempotency.InvalidKey", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal(0L, await this.CountAsync(marker));
    }

    [Fact]
    public async Task Create_ShouldReturnBadRequest_WhenKeyIsEmpty()
    {
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(Alice);

        HttpContext response = await this._factory.Server.SendAsync(
            context =>
            {
                context.Request.Method = HttpMethods.Post;
                context.Request.Path = $"/api/v1/workspaces/{WorkspaceOne}/investigations";
                context.Request.Scheme = "https";
                context.Request.Headers.Cookie = string.Join("; ", browser.Cookies.Select(x => $"{x.Key}={x.Value}"));
                context.Request.Headers["X-CSRF-TOKEN"] = browser.Token;
                context.Request.Headers[Header] = string.Empty;
                context.Request.ContentType = "application/json";
                byte[] body = JsonSerializer.SerializeToUtf8Bytes(ApiJson.CreateRequest(), JsonSerializerOptions.Web);
                context.Request.Body = new MemoryStream(body);
                context.Request.ContentLength = body.Length;
                context.Features.Set<IHttpRequestBodyDetectionFeature>(new HasBody());
            },
            TestContext.Current.CancellationToken
        );

        Assert.Equal(StatusCodes.Status400BadRequest, response.Response.StatusCode);
        using JsonDocument problem = await JsonDocument.ParseAsync(
            response.Response.Body,
            cancellationToken: TestContext.Current.CancellationToken
        );
        Assert.Equal("Idempotency.InvalidKey", problem.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Create_ShouldNotRevealWorkspace_WhenNonMemberRepeatsKeys()
    {
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);

        using HttpResponseMessage response = await CreateAsync(bob, ApiJson.CreateRequest(), "first", "second");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Workspaces.NotFound", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("""{"title":"a\u0000b","timeRange":{"from":"2026-12-20T13:00:00Z","to":"2026-12-20T14:00:00Z"}}""", "General.Validation")]
    [InlineData("""{"title":"a\ud800b","timeRange":{"from":"2026-12-20T13:00:00Z","to":"2026-12-20T14:00:00Z"}}""", "General.BadRequest")]
    public async Task Create_ShouldReturnBadRequest_WhenTitleCannotBeStored(string json, string expectedCode)
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await client.PostAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations",
            content,
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(expectedCode, (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task List_ShouldReturnBadRequest_WhenSearchContainsNul()
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await client.GetAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations?search=a%00b",
            TestContext.Current.CancellationToken
        );
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "General.InvalidSearch",
            Assert.Single(body.GetProperty("errors").EnumerateArray()).GetProperty("code").GetString()
        );
    }

    [Fact]
    public async Task Create_ShouldReturnExactCreationTime_WhenInvestigationIsReadBack()
    {
        using HttpClient client = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await ApiJson.CreateAsync(client, WorkspaceOne);
        JsonElement created = await ApiJson.ReadAsync(response);
        JsonElement read = await ApiJson.GetAsync(client, WorkspaceOne, created.GetProperty("id").GetGuid());

        Assert.Equal(created.GetProperty("createdAt").GetString(), read.GetProperty("createdAt").GetString());
    }

    [Fact]
    public async Task Seeding_ShouldStoreConfiguredUsersAndMemberships()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        using HttpResponseMessage response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.Equal(4L, await this._factory.ScalarAsync<long>("SELECT count(*) FROM users"));
        Assert.Equal(4L, await this._factory.ScalarAsync<long>("SELECT count(*) FROM workspace_memberships"));
    }

    private Task<long> CountAsync(string title) =>
        this._factory.ScalarAsync<long>("SELECT count(*) FROM investigations WHERE title = $1", title);

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, object request, params string[] keys)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/workspaces/{WorkspaceOne}/investigations")
        {
            Content = System.Net.Http.Json.JsonContent.Create(request),
        };
        message.Headers.TryAddWithoutValidation(Header, keys);

        return client.SendAsync(message, TestContext.Current.CancellationToken);
    }

    private sealed class HasBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }
}
