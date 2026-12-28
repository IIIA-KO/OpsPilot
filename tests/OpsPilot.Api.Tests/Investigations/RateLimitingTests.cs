using System.Net;
using System.Net.Http.Json;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class RateLimitingTests : IClassFixture<RateLimitedInvestigationApiFactory>
{
    private readonly RateLimitedInvestigationApiFactory _factory;

    public RateLimitingTests(RateLimitedInvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Create_ShouldReturnTooManyRequestsForThatUserOnly_WhenLimitIsExceeded()
    {
        using HttpClient alice = this._factory.ClientFor(InvestigationApiFactory.Alice);
        using HttpClient bob = this._factory.ClientFor(InvestigationApiFactory.Bob);

        for (int i = 0; i < 2; i++)
        {
            using HttpResponseMessage allowed = await ApiJson.CreateAsync(alice, InvestigationApiFactory.WorkspaceOne);
            Assert.Equal(HttpStatusCode.Accepted, allowed.StatusCode);
        }

        using HttpResponseMessage limited = await ApiJson.CreateAsync(alice, InvestigationApiFactory.WorkspaceOne);
        using HttpResponseMessage otherUser = await ApiJson.CreateAsync(bob, InvestigationApiFactory.WorkspaceTwo);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("application/problem+json", limited.Content.Headers.ContentType?.MediaType);
        Assert.Equal("General.RateLimitExceeded", (await ApiJson.ReadAsync(limited)).GetProperty("code").GetString());
        Assert.True(limited.Headers.RetryAfter is not null);
        Assert.Equal(HttpStatusCode.Accepted, otherUser.StatusCode);
    }

    [Fact]
    public async Task Cancel_ShouldHaveALimitOfItsOwn()
    {
        using HttpClient vic = this._factory.ClientFor(InvestigationApiFactory.Vic);
        for (int i = 0; i < 2; i++)
        {
            using HttpResponseMessage allowed =
                await ApiJson.CancelAsync(vic, InvestigationApiFactory.WorkspaceOne, Guid.NewGuid());
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        using HttpResponseMessage limited =
            await ApiJson.CancelAsync(vic, InvestigationApiFactory.WorkspaceOne, Guid.NewGuid());
        using HttpResponseMessage creation = await ApiJson.CreateAsync(vic, InvestigationApiFactory.WorkspaceOne);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.Forbidden, creation.StatusCode);
    }

    [Fact]
    public async Task ChangeAISettings_ShouldReturnTooManyRequests_WhenLimitIsExceeded()
    {
        using HttpClient client = this._factory.ClientFor(InvestigationApiFactory.Vic);
        var address = new Uri($"/api/v1/workspaces/{InvestigationApiFactory.WorkspaceOne}/ai-settings", UriKind.Relative);
        HttpStatusCode last = default;
        for (int i = 0; i < 11; i++)
        {
            using HttpResponseMessage response = await client.PutAsJsonAsync(
                address, new { analysisEnabled = true }, TestContext.Current.CancellationToken);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, last);
            last = response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last);
    }

    [Fact]
    public async Task Retry_ShouldShareCreationLimit()
    {
        using HttpClient mia = this._factory.ClientFor(InvestigationApiFactory.Mia);
        Guid id = await ApiJson.CreateIdAsync(mia, InvestigationApiFactory.WorkspaceOne);
        await this._factory.FailAsync(id);

        using HttpResponseMessage allowed = await ApiJson.RetryAsync(mia, InvestigationApiFactory.WorkspaceOne, id);
        using HttpResponseMessage limited = await ApiJson.RetryAsync(mia, InvestigationApiFactory.WorkspaceOne, id);

        Assert.Equal(HttpStatusCode.Accepted, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);
    }
}
