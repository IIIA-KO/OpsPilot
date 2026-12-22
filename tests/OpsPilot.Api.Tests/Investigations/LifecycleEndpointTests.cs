using System.Net;
using System.Text.Json;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class LifecycleEndpointTests : IClassFixture<InvestigationApiFactory>
{
    private static readonly Guid Alice = InvestigationApiFactory.Alice;
    private static readonly Guid WorkspaceOne = InvestigationApiFactory.WorkspaceOne;

    private readonly InvestigationApiFactory _factory;

    public LifecycleEndpointTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Cancel_ShouldTakeEffectAtOnce_WhenInvestigationIsNotStarted()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne);

        using HttpResponseMessage response = await ApiJson.CancelAsync(client, WorkspaceOne, id);
        JsonElement body = await ApiJson.ReadAsync(response);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(["id", "status", "cancellationRequested"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Equal("cancelled", body.GetProperty("status").GetString());
        Assert.True(body.GetProperty("cancellationRequested").GetBoolean());

        JsonElement investigation = await ApiJson.GetAsync(client, WorkspaceOne, id);
        Assert.Equal("cancelled", investigation.GetProperty("status").GetString());
        Assert.True(investigation.GetProperty("cancellationRequested").GetBoolean());
    }

    [Fact]
    public async Task Cancel_ShouldRequestCancellationRepeatedly_WhenInvestigationIsRunning()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne);
        await this._factory.StartAsync(id);

        using HttpResponseMessage first = await ApiJson.CancelAsync(client, WorkspaceOne, id);
        using HttpResponseMessage second = await ApiJson.CancelAsync(client, WorkspaceOne, id);
        JsonElement body = await ApiJson.ReadAsync(second);
        JsonElement investigation = await ApiJson.GetAsync(client, WorkspaceOne, id);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal("running", body.GetProperty("status").GetString());
        Assert.True(body.GetProperty("cancellationRequested").GetBoolean());
        Assert.True(investigation.GetProperty("cancellationRequested").GetBoolean());
    }

    [Theory]
    [InlineData("completed")]
    [InlineData("failed")]
    [InlineData("cancelled")]
    public async Task Cancel_ShouldReturnConflict_WhenInvestigationIsFinished(string state)
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await this.CreateInStateAsync(client, state);

        using HttpResponseMessage response = await ApiJson.CancelAsync(client, WorkspaceOne, id);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Investigations.CannotBeCancelled");
    }

    [Fact]
    public async Task Cancel_ShouldReturnForbidden_WhenMemberIsNotCreator()
    {
        using HttpClient alice = this._factory.ClientFor(Alice);
        using HttpClient mia = this._factory.ClientFor(InvestigationApiFactory.Mia);
        Guid id = await ApiJson.CreateIdAsync(alice, WorkspaceOne);

        using HttpResponseMessage response = await ApiJson.CancelAsync(mia, WorkspaceOne, id);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Workspaces.AccessDenied");
        Assert.Equal("pending", (await ApiJson.GetAsync(alice, WorkspaceOne, id)).GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("retry")]
    public async Task CancelAndRetry_ShouldReturnForbidden_WhenUserIsViewer(string action)
    {
        using HttpClient alice = this._factory.ClientFor(Alice);
        using HttpClient viewer = this._factory.ClientFor(InvestigationApiFactory.Vic);
        Guid id = await this.CreateInStateAsync(alice, action == "retry" ? "failed" : "pending");

        using HttpResponseMessage response = await ActAsync(viewer, action, id);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Workspaces.AccessDenied");
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("retry")]
    public async Task CancelAndRetry_ShouldReturnNotFoundAndChangeNothing_WhenInvestigationBelongsToAnotherWorkspace(string action)
    {
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);
        Guid id = await ApiJson.CreateIdAsync(bob, InvestigationApiFactory.WorkspaceTwo);
        if (action == "retry")
        {
            await this._factory.FailAsync(id);
        }

        using HttpClient alice = this._factory.ClientFor(Alice);

        using HttpResponseMessage response = await ActAsync(alice, action, id);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Investigations.NotFound");
        JsonElement unchanged = await ApiJson.GetAsync(bob, InvestigationApiFactory.WorkspaceTwo, id);
        Assert.Equal(action == "retry" ? "failed" : "pending", unchanged.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Get_ShouldReturnSafeFailure_WhenInvestigationFailed()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await this.CreateInStateAsync(client, "failed");

        JsonElement failure = (await ApiJson.GetAsync(client, WorkspaceOne, id)).GetProperty("failure");

        Assert.Equal(["code", "message"], failure.EnumerateObject().Select(p => p.Name));
        Assert.Equal("Investigations.ProcessingFailed", failure.GetProperty("code").GetString());
        Assert.Equal("The investigation could not be processed.", failure.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Retry_ShouldQueueInvestigationForCaller_WhenInvestigationFailed()
    {
        using HttpClient alice = this._factory.ClientFor(Alice);
        using HttpClient mia = this._factory.ClientFor(InvestigationApiFactory.Mia);
        Guid id = await this.CreateInStateAsync(alice, "failed");

        using HttpResponseMessage response = await ApiJson.RetryAsync(mia, WorkspaceOne, id);
        JsonElement body = await ApiJson.ReadAsync(response);
        JsonElement investigation = await ApiJson.GetAsync(mia, WorkspaceOne, id);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        string statusUrl = $"/api/v1/workspaces/{WorkspaceOne}/investigations/{id}";
        Assert.Equal(statusUrl, response.Headers.Location?.OriginalString);
        Assert.Equal(["id", "title", "status", "createdAt", "statusUrl"], body.EnumerateObject().Select(p => p.Name));
        Assert.Equal(statusUrl, body.GetProperty("statusUrl").GetString());
        Assert.Equal("pending", body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, investigation.GetProperty("failure").ValueKind);
        Assert.False(investigation.GetProperty("cancellationRequested").GetBoolean());
        Assert.Equal(
            InvestigationApiFactory.Mia,
            await this._factory.ScalarAsync<Guid>(
                "SELECT initiated_by_user_id FROM background_jobs WHERE investigation_id = $1 AND status = 'Pending'",
                id
            )
        );
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("running")]
    [InlineData("completed")]
    [InlineData("cancelled")]
    public async Task Retry_ShouldReturnConflict_WhenInvestigationDidNotFail(string state)
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await this.CreateInStateAsync(client, state);

        using HttpResponseMessage response = await ApiJson.RetryAsync(client, WorkspaceOne, id);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Investigations.InvalidStateTransition");
    }

    [Fact]
    public async Task Retry_ShouldQueueOneJob_WhenRequestsAreSimultaneous()
    {
        using HttpClient client = this._factory.ClientFor(Alice);
        Guid id = await this.CreateInStateAsync(client, "failed");

        HttpResponseMessage[] responses = await Task.WhenAll(
            ApiJson.RetryAsync(client, WorkspaceOne, id),
            ApiJson.RetryAsync(client, WorkspaceOne, id)
        );

        Assert.Equal(
            [HttpStatusCode.Accepted, HttpStatusCode.Conflict],
            responses.Select(response => response.StatusCode).Order()
        );
        Assert.Equal(
            1L,
            await this._factory.ScalarAsync<long>(
                "SELECT count(*) FROM background_jobs WHERE investigation_id = $1 AND status = 'Pending'",
                id
            )
        );
        foreach (HttpResponseMessage response in responses)
        {
            response.Dispose();
        }
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient client, string action, Guid investigationId) =>
        action == "cancel"
            ? ApiJson.CancelAsync(client, WorkspaceOne, investigationId)
            : ApiJson.RetryAsync(client, WorkspaceOne, investigationId);

    private async Task<Guid> CreateInStateAsync(HttpClient client, string state)
    {
        Guid id = await ApiJson.CreateIdAsync(client, WorkspaceOne);
        switch (state)
        {
            case "pending":
                break;
            case "running":
                await this._factory.StartAsync(id);
                break;
            case "completed":
                await this._factory.CompleteAsync(id);
                break;
            case "failed":
                await this._factory.FailAsync(id);
                break;
            case "cancelled":
                using (HttpResponseMessage response = await ApiJson.CancelAsync(client, WorkspaceOne, id))
                {
                    response.EnsureSuccessStatusCode();
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, null);
        }

        return id;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(code, (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }
}
