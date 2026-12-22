using System.Net;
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
    public async Task Creation_over_the_limit_gets_429_problem_for_that_user_only()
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
}
