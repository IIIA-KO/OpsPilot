using System.Net;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Demo;

public sealed class DemoConfigurationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task DemoEndpoints_ShouldNotExist_WhenDemoIsOff()
    {
        using var factory = new ApiFactory();
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();
        string workspace = $"/api/v1/workspaces/{Guid.NewGuid()}/demo";

        using HttpResponseMessage signIn = await browser.PostAsync("/api/v1/auth/demo");
        using HttpResponseMessage get = await browser.GetAsync(workspace);
        using HttpResponseMessage start = await browser.PostAsync($"{workspace}/incidents/database-timeout/start");
        using HttpResponseMessage investigate = await browser.PostAsync($"{workspace}/runs/{Guid.NewGuid()}/investigate");

        Assert.All(
            new[] { signIn, get, start, investigate },
            response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode)
        );
        using HttpResponseMessage health = await browser.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }
}
