using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Accounts;

public sealed partial class AntiforgeryTests : IClassFixture<InvestigationApiFactory>
{
    private readonly InvestigationApiFactory _factory;

    public AntiforgeryTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnsafeRequest_ShouldBeRejected_WhenTokenIsMissing_ForEveryMappedEndpoint(bool signedIn)
    {
        using var browser = new Browser(this._factory);
        if (signedIn)
        {
            await browser.SignInAsync(await this._factory.AddUserAsync());
        }
        else
        {
            await browser.RefreshTokenAsync();
        }

        List<string> checkedEndpoints = [];
        foreach (RouteEndpoint endpoint in this._factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>())
        {
            string path = "/" + endpoint.RoutePattern.RawText!.TrimStart('/');
            IReadOnlyList<string> methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods
                ?? ["POST", "PUT", "PATCH", "DELETE"];
            foreach (string method in methods.Where(x => x is not ("GET" or "HEAD" or "OPTIONS" or "TRACE")))
            {
                if (!path.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                using HttpResponseMessage response = await browser.SendAsync(
                    new HttpMethod(method),
                    RouteParameter().Replace(path, Guid.NewGuid().ToString()),
                    new { }
                );
                checkedEndpoints.Add($"{method} {path}");

                // Without a session, a protected endpoint answers 401 before the token is looked at.
                if (!signedIn && response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    continue;
                }

                Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{method} {path}: {response.StatusCode}");
                Assert.Equal(
                    "General.InvalidAntiforgeryToken",
                    (await ApiJson.ReadAsync(response)).GetProperty("code").GetString()
                );
            }
        }

        Assert.Superset(
            new HashSet<string>
            {
                "POST /api/v1/auth/login",
                "POST /api/v1/auth/logout",
                "POST /api/v1/auth/register",
                "POST /api/v1/auth/change-password",
                "POST /api/v1/workspaces/{workspaceId:guid}/investigations",
                "POST /api/v1/workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/cancel",
                "POST /api/v1/workspaces/{workspaceId:guid}/investigations/{investigationId:guid}/retry",
            },
            checkedEndpoints.ToHashSet()
        );
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("invalid")]
    [InlineData("another user's")]
    [InlineData("anonymous")]
    [InlineData("without its cookie")]
    public async Task Logout_ShouldBeRejected_WhenTokenDoesNotMatch(string kind)
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        string anonymous = await browser.RefreshTokenAsync();
        await browser.SignInAsync(id);
        using var other = new Browser(this._factory);
        await other.SignInAsync(await this._factory.AddUserAsync());
        string? token = kind switch
        {
            "invalid" => "not-a-token",
            "another user's" => other.Token,
            "anonymous" => anonymous,
            "without its cookie" => browser.Token,
            _ => null,
        };
        if (kind == "without its cookie")
        {
            browser.Cookies.Remove(Browser.CsrfCookie);
        }

        using HttpResponseMessage response =
            await browser.SendAsync(HttpMethod.Post, "/api/v1/auth/logout", token: token);
        using HttpResponseMessage me = await browser.MeAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("General.InvalidAntiforgeryToken", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Logout_ShouldNotAcceptTheTokenFromAFormField()
    {
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = browser.Token!,
        });

        using HttpResponseMessage response = await browser.SendAsync(HttpMethod.Post, "/api/v1/auth/logout", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("General.InvalidAntiforgeryToken", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task UnsafeRequest_ShouldKeepItsOwnStatus_WhenNoRouteMatches()
    {
        using var browser = new Browser(this._factory);

        using HttpResponseMessage unknown = await browser.PostAsync("/api/v1/nothing");
        using HttpResponseMessage wrongMethod = await browser.SendAsync(HttpMethod.Delete, "/api/v1/auth/login");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex RouteParameter();
}
