using System.Net;
using System.Text.Json;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Evidence;

public sealed class EvidenceEndpointTests : IClassFixture<InvestigationApiFactory>
{
    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;
    private static readonly Guid WorkspaceTwo = InvestigationApiFactory.WorkspaceTwo;

    private readonly InvestigationApiFactory _factory;

    public EvidenceEndpointTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task ListEvidence_ShouldFollowTheEventsAndLeaveOutTheContentOfLogs()
    {
        (Guid id, Guid logId, Guid metricId) = await this.CollectedAsync();
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        JsonElement[] items = await ItemsAsync(viewer, $"{id}/evidence");

        Assert.Equal([metricId, logId], items.Select(x => x.GetProperty("id").GetGuid()));
        Assert.Equal(["metric", "log"], items.Select(x => x.GetProperty("type").GetString()));
        Assert.Equal(["error-rate", "error-logs"], items.Select(x => x.GetProperty("signal").GetString()));
        Assert.Equal("ratio", items[0].GetProperty("content").GetProperty("unit").GetString());
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("content").ValueKind);
        Assert.Equal("Error from api: pool exhausted", items[1].GetProperty("summary").GetString());
    }

    [Fact]
    public async Task GetEvidence_ShouldReturnTheContentAsPlainData()
    {
        (Guid id, Guid logId, _) = await this.CollectedAsync();
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        using HttpResponseMessage response = await GetAsync(viewer, WorkspaceOne, $"{id}/evidence/{logId}");
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("<b>pool exhausted</b>", body.GetProperty("content").GetProperty("message").GetString());
        Assert.Equal(TestIntegrations.IdFor(WorkspaceOne), body.GetProperty("integrationId").GetGuid());
    }

    [Fact]
    public async Task GetEvidence_ShouldReturnNotFound_WhenItBelongsToAnotherInvestigation()
    {
        (_, Guid logId, _) = await this.CollectedAsync();
        (Guid other, _, _) = await this.CollectedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);

        using HttpResponseMessage response = await GetAsync(alice, WorkspaceOne, $"{other}/evidence/{logId}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Evidence.NotFound", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task ListCollections_ShouldShowFailedSourcesWithoutTheQuery()
    {
        (Guid id, _, _) = await this.CollectedAsync();
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        JsonElement[] items = await ItemsAsync(viewer, $"{id}/evidence-collections");

        Assert.Equal(["collected", "failed"], items.Select(x => x.GetProperty("outcome").GetString()));
        Assert.Equal(JsonValueKind.Null, items[0].GetProperty("error").ValueKind);
        Assert.Equal("Integrations.Unavailable", items[1].GetProperty("error").GetProperty("code").GetString());
        Assert.All(items, x => Assert.False(x.TryGetProperty("query", out _)));
    }

    [Theory]
    [InlineData("evidence")]
    [InlineData("evidence/{evidenceId}")]
    [InlineData("evidence-collections")]
    public async Task Evidence_ShouldReturnNotFound_WhenItBelongsToAnotherWorkspace(string path)
    {
        (Guid id, Guid logId, _) = await this.CollectedAsync();
        path = $"{id}/{path.Replace("{evidenceId}", logId.ToString(), StringComparison.Ordinal)}";
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        using HttpClient anonymous = this._factory.CreateClient();

        using HttpResponseMessage own = await GetAsync(bob, WorkspaceTwo, path);
        using HttpResponseMessage foreign = await GetAsync(bob, WorkspaceOne, path);
        using HttpResponseMessage unauthenticated = await GetAsync(anonymous, WorkspaceOne, path);

        Assert.Equal(HttpStatusCode.NotFound, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid workspaceId, string path) =>
        client.GetAsync(
            new Uri($"/api/v1/workspaces/{workspaceId}/investigations/{path}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

    private static async Task<JsonElement[]> ItemsAsync(HttpClient client, string path)
    {
        using HttpResponseMessage response = await GetAsync(client, WorkspaceOne, path);

        return [.. (await ApiJson.ReadAsync(response)).GetProperty("items").EnumerateArray()];
    }

    private async Task<(Guid Id, Guid LogId, Guid MetricId)> CollectedAsync()
    {
        using HttpClient client = this._factory.ClientFor(InvestigationApiFactory.Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne);
        var logId = Guid.CreateVersion7();
        var metricId = Guid.CreateVersion7();
        await this._factory.ExecuteAsync(
            """
            INSERT INTO evidence (id, workspace_id, investigation_id, source_integration_id, evidence_type, signal, source, summary,
                content, content_hash, event_timestamp, collected_at, created_at)
            VALUES
                ($1, $3, $4, $5, 'Log', 'ErrorLogs', 'Loki', 'Error from api: pool exhausted',
                    '{"message":"<b>pool exhausted</b>"}', 'hash', '2026-12-20T14:05:00Z', now(), now()),
                ($2, $3, $4, $5, 'Metric', 'ErrorRate', 'Prometheus', 'ErrorRate of api', '{"unit":"ratio"}', 'hash',
                    '2026-12-20T14:01:00Z', now(), now())
            """,
            logId,
            metricId,
            WorkspaceOne,
            id,
            TestIntegrations.IdFor(WorkspaceOne)
        );
        await this._factory.ExecuteAsync(
            """
            INSERT INTO evidence_collections (workspace_id, investigation_id, integration_id, signal, source, job_id, outcome,
                error_code, error_message, query, item_count, withheld_count, is_truncated, collected_at)
            VALUES
                ($1, $2, $3, 'ErrorRate', 'Prometheus', $2, 'Collected', NULL, NULL, 'secret query', 1, 0, false, now()),
                ($1, $2, $3, 'Latency', 'Prometheus', $2, 'Failed', 'Integrations.Unavailable', 'It did not answer.', NULL, 0, 0, false, now())
            """,
            WorkspaceOne,
            id,
            TestIntegrations.IdFor(WorkspaceOne)
        );

        return (id, logId, metricId);
    }
}
