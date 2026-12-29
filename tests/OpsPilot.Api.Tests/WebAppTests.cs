using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Api.Tests;

public sealed class WebAppTests : IClassFixture<ApiFactory>, IDisposable
{
    private const string Page = "<!doctype html><title>OpsPilot</title>";

    private readonly string _root = Directory.CreateTempSubdirectory("opspilot-web-").FullName;
    private readonly WebApplicationFactory<Program> _factory;

    public WebAppTests(ApiFactory factory)
    {
        Directory.CreateDirectory(Path.Combine(this._root, "assets"));
        File.WriteAllText(Path.Combine(this._root, "index.html"), Page);
        File.WriteAllText(Path.Combine(this._root, "assets", "app-1a2b.js"), "export {}");
        this._factory = factory.WithWebHostBuilder(builder => builder.UseWebRoot(this._root));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/")]
    [InlineData("/login")]
    [InlineData("/workspaces/0193f0a0-0000-7000-8000-0000000001a1/integrations")]
    public async Task Page_ShouldBeTheEntryPageWithASecurityPolicy(string path)
    {
        using HttpClient client = this._factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Page, await response.Content.ReadAsStringAsync(Token));
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoCache);
        string policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain("unsafe", policy);
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task Asset_ShouldBeCachedForGood()
    {
        using HttpClient client = this._factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/assets/app-1a2b.js", Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("immutable", response.Headers.CacheControl!.ToString());
    }

    [Theory]
    [InlineData("/assets/app-1a2b.js", "br")]
    [InlineData("/api/v1/workspaces", null)]
    [InlineData("/login", null)]
    public async Task Response_ShouldBeCompressed_WhenItIsAPublicAsset(string path, string? encoding)
    {
        using HttpClient client = this._factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.AcceptEncoding.ParseAdd("gzip, br");

        using HttpResponseMessage response = await client.SendAsync(request, Token);

        Assert.Equal(encoding, response.Content.Headers.ContentEncoding.SingleOrDefault());
    }

    [Theory]
    [InlineData("GET", "/api/v1/nothing", HttpStatusCode.NotFound)]
    [InlineData("GET", "/api/v1/auth/login", HttpStatusCode.MethodNotAllowed)]
    [InlineData("GET", "/health/nothing", HttpStatusCode.NotFound)]
    [InlineData("GET", "/openapi/nothing", HttpStatusCode.NotFound)]
    [InlineData("GET", "/assets/old-3c4d.js", HttpStatusCode.NotFound)]
    [InlineData("POST", "/login", HttpStatusCode.NotFound)]
    public async Task OtherRequest_ShouldNotGetThePage(string method, string path, HttpStatusCode expected)
    {
        using HttpClient client = this._factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        using HttpResponseMessage response = await client.SendAsync(request, Token);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ApiResponse_ShouldKeepItsSecurityHeaders_WhenTheRequestCrashes()
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddScoped<IWorkspaceSetup, BrokenSetup>()));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/setup", Token);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Fact]
    public async Task ApiResponse_ShouldNotBeStored()
    {
        using HttpClient client = this._factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/api/v1/workspaces", Token);

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    public void Dispose()
    {
        this._factory.Dispose();
        Directory.Delete(this._root, recursive: true);
    }

    private sealed class BrokenSetup : IWorkspaceSetup
    {
        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Broken on purpose.");

        public Task<Result<ProvisionedAccount>> ClaimAsync(
            string code,
            NewOwner owner,
            ClientInfo? client,
            CancellationToken cancellationToken
        ) => throw new InvalidOperationException("Broken on purpose.");
    }
}
