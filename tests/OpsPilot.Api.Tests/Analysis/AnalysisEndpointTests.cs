using System.Net;
using System.Text.Json;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Analysis;

public sealed class AnalysisEndpointTests : IClassFixture<InvestigationApiFactory>
{
    private const string Context = """{"evidence":  [], "note": "<b>exact</b>"}""";

    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;
    private static readonly Guid WorkspaceTwo = InvestigationApiFactory.WorkspaceTwo;

    private readonly InvestigationApiFactory _factory;

    public AnalysisEndpointTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task GetResult_ShouldReturnReportAndDraft()
    {
        (Guid id, _) = await this.AnalyzedAsync();
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        using HttpResponseMessage response = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/result");
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            ["investigationId", "version", "model", "usage", "generatedAt", "analysis", "rcaDraft"],
            body.EnumerateObject().Select(x => x.Name)
        );
        Assert.Equal("stub-model", body.GetProperty("model").GetProperty("name").GetString());
        Assert.Equal(100, body.GetProperty("usage").GetProperty("inputTokens").GetInt32());
        Assert.Equal("1.0", body.GetProperty("analysis").GetProperty("schemaVersion").GetString());
        Assert.Equal("Medium", body.GetProperty("analysis").GetProperty("overallConfidence").GetProperty("level").GetString());
        Assert.Equal("Slow database", body.GetProperty("rcaDraft").GetProperty("likelyCause").GetProperty("title").GetString());
    }

    [Fact]
    public async Task GetResult_ShouldReturnConflict_WhenThereIsNoResult()
    {
        using HttpClient client = this._factory.ClientFor(InvestigationApiFactory.Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne);

        using HttpResponseMessage response = await GetAsync(client, WorkspaceOne, $"investigations/{id}/result");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Analysis.NotAvailable", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task GetRequest_ShouldReturnExactlyWhatWasSent()
    {
        (Guid id, Guid requestId) = await this.AnalyzedAsync();
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        using HttpResponseMessage list = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/ai-requests");
        using HttpResponseMessage single = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/ai-requests/{requestId}");

        JsonElement item = Assert.Single((await ApiJson.ReadAsync(list)).GetProperty("items").EnumerateArray());
        Assert.Equal(["id", "model", "evidenceCount", "createdAt"], item.EnumerateObject().Select(x => x.Name));
        Assert.Equal(1, item.GetProperty("evidenceCount").GetInt32());
        Assert.Equal(Context, (await ApiJson.ReadAsync(single)).GetProperty("context").GetString());
    }

    [Theory]
    [InlineData("result")]
    [InlineData("ai-requests")]
    [InlineData("ai-requests/{requestId}")]
    public async Task Analysis_ShouldReturnNotFound_WhenItBelongsToAnotherWorkspace(string path)
    {
        (Guid id, Guid requestId) = await this.AnalyzedAsync();
        path = $"investigations/{id}/{path.Replace("{requestId}", requestId.ToString(), StringComparison.Ordinal)}";
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        using HttpClient anonymous = this._factory.CreateClient();

        using HttpResponseMessage own = await GetAsync(bob, WorkspaceTwo, path);
        using HttpResponseMessage foreign = await GetAsync(bob, WorkspaceOne, path);
        using HttpResponseMessage unauthenticated = await GetAsync(anonymous, WorkspaceOne, path);

        Assert.Equal(HttpStatusCode.NotFound, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }

    [Fact]
    public async Task Settings_ShouldBeOffAtFirstAndChangedByAdminWithAudit()
    {
        var workspaceId = Guid.CreateVersion7();
        Guid adminId = await this._factory.AddUserAsync(workspaceId, WorkspaceRole.Admin);
        using HttpClient admin = this._factory.ClientFor(adminId);

        Assert.False(await EnabledAsync(admin, workspaceId));
        using HttpResponseMessage changed = await PutAsync(admin, workspaceId, new { analysisEnabled = true });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.True(await EnabledAsync(admin, workspaceId));
        Assert.Equal(1L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM audit_events WHERE action = 'Workspace.AIAnalysisEnabled' AND workspace_id = $1 AND actor_user_id = $2",
            workspaceId,
            adminId
        ));
    }

    [Theory]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Viewer)]
    public async Task ChangeSettings_ShouldReturnForbidden_WhenUserIsNotOwnerOrAdmin(WorkspaceRole role)
    {
        using HttpClient client = this._factory.ClientFor(await this._factory.AddUserAsync(WorkspaceOne, role));

        using HttpResponseMessage response = await PutAsync(client, WorkspaceOne, new { analysisEnabled = true });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await EnabledAsync(client, WorkspaceOne));
    }

    [Fact]
    public async Task ChangeSettings_ShouldReturnNotFoundOrBadRequest_WhenWorkspaceOrBodyIsWrong()
    {
        using HttpClient owner = this._factory.ClientFor(await this._factory.AddUserAsync(Guid.CreateVersion7(), WorkspaceRole.Owner));
        var workspaceId = Guid.CreateVersion7();
        using HttpClient other = this._factory.ClientFor(await this._factory.AddUserAsync(workspaceId, WorkspaceRole.Owner));

        using HttpResponseMessage foreign = await PutAsync(owner, workspaceId, new { analysisEnabled = true });
        using HttpResponseMessage empty = await PutAsync(other, workspaceId, new { });

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.False(await EnabledAsync(other, workspaceId));
    }

    private async Task<(Guid Id, Guid RequestId)> AnalyzedAsync()
    {
        using HttpClient client = this._factory.ClientFor(InvestigationApiFactory.Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne);
        await this._factory.CompleteAsync(id);
        var requestId = Guid.CreateVersion7();
        await this._factory.ExecuteAsync(
            """
            INSERT INTO analysis_requests (id, workspace_id, investigation_id, job_id, provider, model, prompt_version, context, evidence_ids, created_at)
            VALUES ($1, $2, $3, $1, 'Stub', 'stub-model', 'v1', $4, ARRAY[$1], now())
            """,
            requestId,
            WorkspaceOne,
            id,
            Context
        );
        await this._factory.ExecuteAsync(
            """
            INSERT INTO investigation_results (id, workspace_id, investigation_id, version, provider, model, prompt_version, schema_version,
                content, input_tokens, output_tokens, duration_ms, created_at)
            VALUES (gen_random_uuid(), $1, $2, 1, 'Stub', 'stub-model', 'v1', '1.0', $3::jsonb, 100, 20, 5, now())
            """,
            WorkspaceOne,
            id,
            StubAIProvider.Report(requestId.ToString())
        );

        return (id, requestId);
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid workspaceId, string path) =>
        client.GetAsync($"/api/v1/workspaces/{workspaceId}/{path}", TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, Guid workspaceId, object body) =>
        client.PutAsJsonAsync($"/api/v1/workspaces/{workspaceId}/ai-settings", body, TestContext.Current.CancellationToken);

    private static async Task<bool> EnabledAsync(HttpClient client, Guid workspaceId)
    {
        using HttpResponseMessage response = await GetAsync(client, workspaceId, "ai-settings");
        response.EnsureSuccessStatusCode();

        return (await ApiJson.ReadAsync(response)).GetProperty("analysisEnabled").GetBoolean();
    }
}
