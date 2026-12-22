using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class HostConfigurationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public HostConfigurationTests(ApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task DevelopmentUserHeader_ShouldBeIgnored_WhenEnvironmentIsProduction()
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
    public void RequestBodyLimit_ShouldBeBoundFromConfiguration()
    {
        KestrelServerOptions options = this._factory.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;

        Assert.Equal(65536, options.Limits.MaxRequestBodySize);
    }

    [Fact]
    public async Task OpenApiDocument_ShouldIncludeInvestigationPaths_WhenEnvironmentIsDevelopment()
    {
        using HttpClient client = this._factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development")).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v1/workspaces/{workspaceId}/investigations", body, StringComparison.Ordinal);
        Assert.Contains(DevelopmentAuthenticationHandler.UserHeader, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenApiDocument_ShouldNotBeServed_WhenEnvironmentIsProduction()
    {
        using HttpClient client = this._factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production")).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task OpenApiDocument_ShouldDescribeCancelRetryAndIdempotencyKey()
    {
        using HttpClient client = this._factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development")).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        JsonElement paths = (await ApiJson.ReadAsync(response)).GetProperty("paths");

        const string Collection = "/api/v1/workspaces/{workspaceId}/investigations";
        JsonElement create = paths.GetProperty(Collection).GetProperty("post");
        Assert.True(create.GetProperty("responses").TryGetProperty("409", out _));
        JsonElement header = Assert.Single(
            create.GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "Idempotency-Key"
        );
        Assert.Equal("header", header.GetProperty("in").GetString());
        Assert.False(header.TryGetProperty("required", out JsonElement required) && required.GetBoolean());

        string[] expected = ["202", "401", "403", "404", "409"];
        foreach (string action in (string[])["cancel", "retry"])
        {
            JsonElement responses = paths.GetProperty($"{Collection}/{{investigationId}}/{action}")
                .GetProperty("post")
                .GetProperty("responses");
            Assert.All(
                expected,
                status => Assert.True(responses.TryGetProperty(status, out _), $"{action} lacks {status}")
            );
        }
    }
}
