using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class HostConfigurationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HostConfigurationTests(WebApplicationFactory<Program> factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Development_user_header_is_ignored_in_production()
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(DevelopmentAuthenticationHandler.UserHeader, InvestigationApiFactory.Alice.ToString());

        using HttpResponseMessage response = await client.GetAsync(
            $"/api/v1/workspaces/{InvestigationApiFactory.WorkspaceOne}/investigations",
            TestContext.Current.CancellationToken
        );

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void Request_body_limit_is_bound_from_configuration()
    {
        KestrelServerOptions options = this._factory.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;

        Assert.Equal(65536, options.Limits.MaxRequestBodySize);
    }

    [Fact]
    public async Task OpenApi_document_is_served_in_development_with_investigation_paths()
    {
        using HttpClient client = this._factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development")).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/workspaces/{workspaceId}/investigations", body, StringComparison.Ordinal);
        Assert.Contains(DevelopmentAuthenticationHandler.UserHeader, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenApi_document_is_not_served_in_production()
    {
        using HttpClient client = this._factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
