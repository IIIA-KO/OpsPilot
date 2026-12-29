using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.RcaDocuments;

public sealed class RcaDocumentEndpointTests : IClassFixture<InvestigationApiFactory>
{
    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;
    private static readonly Guid WorkspaceTwo = InvestigationApiFactory.WorkspaceTwo;

    private readonly InvestigationApiFactory _factory;

    public RcaDocumentEndpointTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Create_ShouldStartFromTheMainResult()
    {
        Guid id = await this.AnalyzedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);

        using HttpResponseMessage missing = await GetAsync(viewer, WorkspaceOne, id);
        using HttpResponseMessage created = await CreateAsync(alice, id);
        using HttpResponseMessage second = await CreateAsync(alice, id);
        using HttpResponseMessage read = await GetAsync(viewer, WorkspaceOne, id);

        Assert.Equal("RcaDocuments.NotFound", await CodeAsync(missing));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "RcaDocuments.AlreadyExists"), (second.StatusCode, await CodeAsync(second)));
        JsonElement document = await ApiJson.ReadAsync(read);
        Assert.Equal(("draft", 1, 1), (
            document.GetProperty("status").GetString(),
            document.GetProperty("revision").GetInt32(),
            document.GetProperty("resultVersion").GetInt32()
        ));
        JsonElement sections = document.GetProperty("sections");
        Assert.Equal("Users waited for the API.", sections.GetProperty("problem").GetString());
        Assert.Equal("- Logs from Loki", sections.GetProperty("resources").GetString());
        Assert.Equal(
            """
            Chain of causes, from the problem to the root cause:
            - 2026-12-20 14:05:00 UTC: Users waited for the API (Evidence 1) because
            - 2026-12-20 14:05:00 UTC: Queries waited for the database (Evidence 1).

            Root cause (likely, medium confidence, not confirmed yet):
            Queries waited.

            Need to verify:
            - Slow query log

            In plain language:
            The database probably answered too slowly.
            """,
            sections.GetProperty("causeChain").GetString());
        Assert.Equal(
            "Proposed. Nothing in this list has been done yet.\n\n"
                + "- Add an index: Index the lookup. Success criterion: Latency falls. (Evidence 1)",
            sections.GetProperty("actions").GetString());
        Assert.Contains("> Evidence 1: api error log [E1]\n> Source: Loki\n", sections.GetProperty("investigation").GetString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, sections.GetProperty("remediations").GetString());
        Assert.Equal(1L, await this.AuditCountAsync(id, "RcaDocument.Created"));
    }

    [Fact]
    public async Task Create_ShouldReplaceTheText_WhenTheCurrentRevisionIsNamed()
    {
        Guid id = await this.DocumentedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient mia = this._factory.ClientFor(InvestigationApiFactory.Mia);
        using HttpClient owner = await this.OwnerAsync();
        using HttpResponseMessage updated = await UpdateAsync(alice, id, 1, "By hand");
        using HttpResponseMessage approved = await ApproveAsync(owner, id, 2);

        using HttpResponseMessage otherMember = await StartAgainAsync(mia, id, 3);
        using HttpResponseMessage stale = await StartAgainAsync(alice, id, 1);
        using HttpResponseMessage replaced = await StartAgainAsync(alice, id, 3);

        Assert.Equal(HttpStatusCode.Forbidden, otherMember.StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "RcaDocuments.Changed"), (stale.StatusCode, await CodeAsync(stale)));
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        JsonElement document = await ApiJson.ReadAsync(replaced);
        Assert.Equal(("draft", 4), (document.GetProperty("status").GetString(), document.GetProperty("revision").GetInt32()));
        Assert.Equal("Users waited for the API.", document.GetProperty("sections").GetProperty("problem").GetString());
        Assert.Equal(1L, await this.AuditCountAsync(id, "RcaDocument.StartedAgain"));
        Assert.Equal(1L, await this.AuditCountAsync(id, "RcaDocument.ApprovalRemoved"));
    }

    [Fact]
    public async Task Create_ShouldReturnNotFound_WhenThereIsNoDocumentToReplace()
    {
        Guid id = await this.AnalyzedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);

        using HttpResponseMessage response = await StartAgainAsync(alice, id, 1);

        Assert.Equal((HttpStatusCode.NotFound, "RcaDocuments.NotFound"), (response.StatusCode, await CodeAsync(response)));
    }

    [Fact]
    public async Task Create_ShouldReturnConflict_WhenThereIsNoResult()
    {
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        Guid id = await ApiJson.CreateIdAsync(alice, WorkspaceOne);

        using HttpResponseMessage response = await CreateAsync(alice, id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_ShouldRemoveTheApprovalAndRefuseAnOldRevision()
    {
        Guid id = await this.DocumentedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient owner = await this.OwnerAsync();

        using HttpResponseMessage approved = await ApproveAsync(owner, id, 1);
        using HttpResponseMessage stale = await UpdateAsync(alice, id, 1, "Changed");
        using HttpResponseMessage updated = await UpdateAsync(alice, id, 2, "Changed");
        using HttpResponseMessage staleApproval = await ApproveAsync(owner, id, 2);

        JsonElement approval = await ApiJson.ReadAsync(approved);
        Assert.Equal("approved", approval.GetProperty("status").GetString());
        Assert.NotEqual(JsonValueKind.Null, approval.GetProperty("approvedBy").ValueKind);
        Assert.Equal((HttpStatusCode.Conflict, "RcaDocuments.Changed"), (stale.StatusCode, await CodeAsync(stale)));
        JsonElement document = await ApiJson.ReadAsync(updated);
        Assert.Equal(("draft", 3), (document.GetProperty("status").GetString(), document.GetProperty("revision").GetInt32()));
        Assert.Equal("Changed", document.GetProperty("sections").GetProperty("problem").GetString());
        Assert.Equal(JsonValueKind.Null, document.GetProperty("approvedBy").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, staleApproval.StatusCode);
        Assert.Equal(1L, await this.AuditCountAsync(id, "RcaDocument.Approved"));
        Assert.Equal(1L, await this.AuditCountAsync(id, "RcaDocument.ApprovalRemoved"));
    }

    [Fact]
    public async Task Members_ShouldEditOnlyTheirOwnDocumentsAndNeverApprove()
    {
        Guid id = await this.DocumentedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient mia = this._factory.ClientFor(InvestigationApiFactory.Mia);
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);
        using HttpClient owner = await this.OwnerAsync();

        using HttpResponseMessage otherMember = await UpdateAsync(mia, id, 1, "No");
        using HttpResponseMessage otherCreate = await CreateAsync(mia, id);
        using HttpResponseMessage asViewer = await UpdateAsync(viewer, id, 1, "No");
        using HttpResponseMessage ownApproval = await ApproveAsync(alice, id, 1);
        using HttpResponseMessage asOwner = await UpdateAsync(owner, id, 1, "By the owner");

        Assert.Equal(HttpStatusCode.Forbidden, otherMember.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, otherCreate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asViewer.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, ownApproval.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asOwner.StatusCode);
    }

    [Fact]
    public async Task Update_ShouldReturnBadRequest_WhenRevisionIsMissingOrTextIsTooLong()
    {
        Guid id = await this.DocumentedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);

        using HttpResponseMessage noRevision = await UpdateAsync(alice, id, null, "Text");
        using HttpResponseMessage tooLong = await UpdateAsync(alice, id, 1, new string('x', 10_001));

        Assert.Equal(HttpStatusCode.BadRequest, noRevision.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task Create_ShouldAcceptARequestWithoutABody()
    {
        Guid id = await this.AnalyzedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);

        using HttpResponseMessage response = await alice.PostAsync(Path(WorkspaceOne, id), null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Update_ShouldKeepOnlyOneChange_WhenSeveralArriveTogether()
    {
        Guid id = await this.DocumentedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient owner = await this.OwnerAsync();

        HttpResponseMessage[] responses = await Task.WhenAll(
            UpdateAsync(alice, id, 1, "First"),
            UpdateAsync(owner, id, 1, "Second"),
            ApproveAsync(owner, id, 1)
        );

        Assert.Single(responses, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Equal(2, responses.Count(x => x.StatusCode == HttpStatusCode.Conflict));
        Assert.All(responses, x => x.Dispose());
    }

    [Fact]
    public void Update_ShouldAllowABodyWithEveryFullSection()
    {
        Endpoint endpoint = this._factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Single(x => x.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "UpdateRcaDocument");

        Assert.True(endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize >= 8 * 10_000 * 6);
    }

    [Fact]
    public async Task Document_ShouldReturnNotFound_WhenItBelongsToAnotherWorkspace()
    {
        Guid id = await this.DocumentedAsync();
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        using HttpClient foreignOwner = this._factory.ClientFor(
            await this._factory.AddUserAsync(Guid.CreateVersion7(), WorkspaceRole.Owner)
        );
        using HttpClient anonymous = this._factory.CreateClient();

        using HttpResponseMessage own = await GetAsync(bob, WorkspaceTwo, id);
        using HttpResponseMessage foreign = await GetAsync(bob, WorkspaceOne, id);
        using HttpResponseMessage update = await UpdateAsync(bob, id, 1, "No");
        using HttpResponseMessage approval = await ApproveAsync(foreignOwner, id, 1);
        using HttpResponseMessage unauthenticated = await GetAsync(anonymous, WorkspaceOne, id);

        Assert.Equal(HttpStatusCode.NotFound, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, approval.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
    }

    private static Uri Path(Guid workspaceId, Guid id, string suffix = "") =>
        new($"/api/v1/workspaces/{workspaceId}/investigations/{id}/rca-document{suffix}", UriKind.Relative);

    private static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid workspaceId, Guid id) =>
        client.GetAsync(Path(workspaceId, id), TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> CreateAsync(HttpClient client, Guid id) =>
        client.PostAsJsonAsync(Path(WorkspaceOne, id), new { }, TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> StartAgainAsync(HttpClient client, Guid id, int replacedRevision) =>
        client.PostAsJsonAsync(Path(WorkspaceOne, id), new { replacedRevision }, TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid id, int? revision, string problem) =>
        client.PutAsJsonAsync(Path(WorkspaceOne, id), new { revision, problem }, TestContext.Current.CancellationToken);

    private static Task<HttpResponseMessage> ApproveAsync(HttpClient client, Guid id, int revision) =>
        client.PostAsJsonAsync(Path(WorkspaceOne, id, "/approve"), new { revision }, TestContext.Current.CancellationToken);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await ApiJson.ReadAsync(response)).GetProperty("code").GetString();

    private async Task<HttpClient> OwnerAsync() =>
        this._factory.ClientFor(await this._factory.AddUserAsync(WorkspaceOne, WorkspaceRole.Owner));

    private Task<long> AuditCountAsync(Guid id, string action) =>
        this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM audit_events WHERE action = $1 AND metadata->>'investigationId' = $2",
            action,
            id.ToString()
        );

    private async Task<Guid> DocumentedAsync()
    {
        Guid id = await this.AnalyzedAsync();
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpResponseMessage created = await CreateAsync(alice, id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        return id;
    }

    private async Task<Guid> AnalyzedAsync()
    {
        using HttpClient client = this._factory.ClientFor(InvestigationApiFactory.Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne, ApiJson.CreateRequest(impact: "Requests wait."));
        await this._factory.CompleteAsync(id);
        var evidenceId = Guid.CreateVersion7();
        string report = StubAIProvider.Report(evidenceId.ToString()).TrimEnd()[..^1]
            + $$$""","evidenceNames":{"E1":"{{{evidenceId}}}"}}""";
        await this._factory.ExecuteAsync(
            """
            INSERT INTO investigation_results (id, workspace_id, investigation_id, version, provider, model, prompt_version, schema_version,
                content, input_tokens, output_tokens, duration_ms, created_at)
            VALUES (gen_random_uuid(), $1, $2, 1, 'Stub', 'stub-model', 'v1', '1.0', $3::jsonb, 100, 20, 5, now())
            """,
            WorkspaceOne,
            id,
            report
        );
        await this._factory.ExecuteAsync(
            """
            INSERT INTO evidence (id, workspace_id, investigation_id, source_integration_id, evidence_type, signal, source, summary,
                content, content_hash, event_timestamp, collected_at, created_at)
            VALUES ($1, $2, $3, $4, 'Log', 'ErrorLogs', 'Loki', 'Error from api: no free connection',
                '{"timestamp":"2026-12-20T14:05:00Z","severity":"Error","service":"api","message":"no free connection","isMessageCut":false,"attributes":{}}',
                'hash', '2026-12-20T14:05:00Z', now(), now())
            """,
            evidenceId,
            WorkspaceOne,
            id,
            TestIntegrations.IdFor(WorkspaceOne)
        );

        return id;
    }
}
