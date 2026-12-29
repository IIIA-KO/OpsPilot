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
            ["investigationId", "version", "model", "usage", "evidence", "generatedAt", "analysis", "rcaDraft"],
            body.EnumerateObject().Select(x => x.Name)
        );
        Assert.Equal("stub-model", body.GetProperty("model").GetProperty("name").GetString());
        Assert.Equal(100, body.GetProperty("usage").GetProperty("inputTokens").GetInt32());
        Assert.Equal("1.2", body.GetProperty("analysis").GetProperty("schemaVersion").GetString());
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
        Assert.Equal(["id", "purpose", "model", "evidenceCount", "createdAt"], item.EnumerateObject().Select(x => x.Name));
        Assert.Equal(1, item.GetProperty("evidenceCount").GetInt32());
        Assert.Equal("analysis", item.GetProperty("purpose").GetString());
        Assert.Equal(Context, (await ApiJson.ReadAsync(single)).GetProperty("context").GetString());
    }

    [Fact]
    public async Task ListEvidenceRequests_ShouldReturnWhatTheAIAskedForWithTheOutcome()
    {
        (Guid id, Guid requestId) = await this.AnalyzedAsync();
        await this._factory.ExecuteAsync("UPDATE analysis_requests SET purpose = 'EvidenceRequests' WHERE id = $1", requestId);
        await this._factory.ExecuteAsync(
            """
            INSERT INTO evidence_requests (id, workspace_id, investigation_id, job_id, round, position, signal, service_name, reason,
                outcome, error_code, error_message, item_count, withheld_count, is_truncated, created_at)
            VALUES
                (gen_random_uuid(), $1, $2, $2, 1, 2, 'Secrets', 'vault', 'Told to.', 'Rejected', 'EvidenceRequests.UnknownSignal', 'No.', 0, 0, false, now()),
                (gen_random_uuid(), $1, $2, $2, 1, 1, 'Logs', 'db', 'A release?', 'NoData', NULL, NULL, 0, 0, false, now())
            """,
            WorkspaceOne,
            id
        );
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        using HttpResponseMessage response = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/evidence-requests");
        using HttpResponseMessage calls = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/ai-requests");

        JsonElement[] items = [.. (await ApiJson.ReadAsync(response)).GetProperty("items").EnumerateArray()];
        Assert.Equal(["no-data", "rejected"], items.Select(x => x.GetProperty("outcome").GetString()));
        Assert.Equal("db", items[0].GetProperty("serviceName").GetString());
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("error").ValueKind);
        Assert.Equal("EvidenceRequests.UnknownSignal", items[1].GetProperty("error").GetProperty("code").GetString());
        Assert.Equal(
            "evidence-requests",
            Assert.Single((await ApiJson.ReadAsync(calls)).GetProperty("items").EnumerateArray()).GetProperty("purpose").GetString()
        );
    }

    [Theory]
    [InlineData("result")]
    [InlineData("results")]
    [InlineData("results/1")]
    [InlineData("analysis-runs")]
    [InlineData("ai-requests")]
    [InlineData("evidence-requests")]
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

    [Fact]
    public async Task Settings_ShouldSwitchEvidenceRequestsApartFromTheAnalysis()
    {
        var workspaceId = Guid.CreateVersion7();
        using HttpClient admin = this._factory.ClientFor(await this._factory.AddUserAsync(workspaceId, WorkspaceRole.Admin));
        using HttpClient member = this._factory.ClientFor(await this._factory.AddUserAsync(workspaceId, WorkspaceRole.Member));

        using HttpResponseMessage denied = await PutAsync(member, workspaceId, new { evidenceRequestsEnabled = true });
        using HttpResponseMessage before = await GetAsync(admin, workspaceId, "ai-settings");
        using HttpResponseMessage changed = await PutAsync(admin, workspaceId, new { evidenceRequestsEnabled = true });

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.False((await ApiJson.ReadAsync(before)).GetProperty("evidenceRequestsEnabled").GetBoolean());
        JsonElement settings = await ApiJson.ReadAsync(changed);
        Assert.True(settings.GetProperty("evidenceRequestsEnabled").GetBoolean());
        Assert.False(settings.GetProperty("analysisEnabled").GetBoolean());
        Assert.Equal(1L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM audit_events WHERE action = 'Workspace.AIEvidenceRequestsEnabled' AND workspace_id = $1",
            workspaceId
        ));
    }

    [Theory]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Viewer)]
    public async Task ChangeSettings_ShouldReturnForbidden_WhenUserIsNotOwnerOrAdmin(WorkspaceRole role)
    {
        var workspaceId = Guid.CreateVersion7();
        using HttpClient client = this._factory.ClientFor(await this._factory.AddUserAsync(workspaceId, role));

        using HttpResponseMessage response = await PutAsync(client, workspaceId, new { analysisEnabled = true });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(await EnabledAsync(client, workspaceId));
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

    [Fact]
    public async Task MainResult_ShouldStayTheFirstUntilAMemberChoosesAnother()
    {
        (Guid id, _) = await this.AnalyzedAsync();
        await this.AddResultAsync(id, 2);
        using HttpClient member = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        Assert.Equal(1, await MainVersionAsync(viewer, id));
        using HttpResponseMessage denied = await ChooseAsync(viewer, id, 2);
        using HttpResponseMessage missing = await ChooseAsync(member, id, 3);
        using HttpResponseMessage chosen = await ChooseAsync(member, id, 2);
        using HttpResponseMessage first = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/results/1");
        using HttpResponseMessage list = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/results");

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, chosen.StatusCode);
        Assert.Equal(2, await MainVersionAsync(viewer, id));
        Assert.Equal(1, (await ApiJson.ReadAsync(first)).GetProperty("version").GetInt32());
        JsonElement results = await ApiJson.ReadAsync(list);
        Assert.Equal(2, results.GetProperty("mainVersion").GetInt32());
        Assert.Equal(2, results.GetProperty("items").GetArrayLength());
        JsonElement item = results.GetProperty("items")[0];
        Assert.Equal(
            ["version", "model", "likelyCause", "overallConfidence", "usage", "evidence", "generatedAt"],
            item.EnumerateObject().Select(x => x.Name)
        );
        Assert.Equal("Slow database", item.GetProperty("likelyCause").GetProperty("title").GetString());
        Assert.Equal("Medium", item.GetProperty("overallConfidence").GetString());
    }

    [Fact]
    public async Task StartRun_ShouldAcceptAMemberAndRefuseAViewer()
    {
        (Guid id, Guid requestId) = await this.AnalyzedAsync();
        Guid providerId = await this.AddProviderAsync(id, requestId);
        using HttpClient member = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        using HttpResponseMessage denied = await StartAsync(viewer, id, providerId);
        using HttpResponseMessage empty = await StartAsync(member, id, null);
        using HttpResponseMessage started = await StartAsync(member, id, providerId);
        using HttpResponseMessage second = await StartAsync(member, id, providerId);
        using HttpResponseMessage list = await GetAsync(viewer, WorkspaceOne, $"investigations/{id}/analysis-runs");

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        Assert.Equal("Analysis.RunInProgress", (await ApiJson.ReadAsync(second)).GetProperty("code").GetString());
        JsonElement run = Assert.Single((await ApiJson.ReadAsync(list)).GetProperty("items").EnumerateArray());
        Assert.Equal(("pending", providerId), (run.GetProperty("status").GetString(), run.GetProperty("providerId").GetGuid()));
        Assert.Equal("completed", (await ApiJson.GetAsync(viewer, WorkspaceOne, id)).GetProperty("status").GetString(), ignoreCase: true);
    }

    private static Task<HttpResponseMessage> StartAsync(HttpClient client, Guid id, Guid? providerId) =>
        client.PostAsJsonAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations/{id}/analysis-runs",
            new { providerId },
            TestContext.Current.CancellationToken
        );

    private static Task<HttpResponseMessage> ChooseAsync(HttpClient client, Guid id, int version) =>
        client.PutAsJsonAsync(
            $"/api/v1/workspaces/{WorkspaceOne}/investigations/{id}/main-result",
            new { version },
            TestContext.Current.CancellationToken
        );

    private static async Task<int> MainVersionAsync(HttpClient client, Guid id)
    {
        using HttpResponseMessage response = await GetAsync(client, WorkspaceOne, $"investigations/{id}/result");

        return (await ApiJson.ReadAsync(response)).GetProperty("version").GetInt32();
    }

    // A provider with consent and one evidence item, which a second analysis needs.
    private async Task<Guid> AddProviderAsync(Guid id, Guid requestId)
    {
        var providerId = Guid.CreateVersion7();
        await this._factory.ExecuteAsync("UPDATE workspaces SET ai_analysis_enabled = true WHERE id = $1", WorkspaceOne);
        await this._factory.ExecuteAsync(
            """
            INSERT INTO ai_providers (id, workspace_id, name, kind, base_url, model, timeout_seconds, maximum_input_tokens,
                maximum_output_tokens, consented_at, consented_by_user_id, created_at, updated_at)
            VALUES ($1, $2, $1::text, 'OpenAICompatible', 'https://ai.example.com', 'model', 60, 32000, 16000, now(), $3, now(), now())
            """,
            providerId,
            WorkspaceOne,
            InvestigationApiFactory.Alice
        );
        await this._factory.ExecuteAsync(
            """
            INSERT INTO evidence (id, workspace_id, investigation_id, source_integration_id, evidence_type, signal, source, content,
                content_hash, collected_at, created_at)
            VALUES ($1, $2, $3, $4, 'Metric', 'RequestRate', 'Prometheus', '{}', 'hash', now(), now())
            """,
            requestId,
            WorkspaceOne,
            id,
            TestIntegrations.IdFor(WorkspaceOne)
        );

        return providerId;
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
        await this.AddResultAsync(id, 1);

        return (id, requestId);
    }

    private Task<int> AddResultAsync(Guid id, int version) =>
        this._factory.ExecuteAsync(
            """
            INSERT INTO investigation_results (id, workspace_id, investigation_id, version, provider, model, prompt_version, schema_version,
                content, input_tokens, output_tokens, duration_ms, created_at)
            VALUES (gen_random_uuid(), $1, $2, $4, 'Stub', 'stub-model', 'v1', '1.0', $3::jsonb, 100, 20, 5, now())
            """,
            WorkspaceOne,
            id,
            StubAIProvider.Report(Guid.NewGuid().ToString()),
            version
        );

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
