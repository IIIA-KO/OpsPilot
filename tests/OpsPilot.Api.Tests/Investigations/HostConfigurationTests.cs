using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
        Assert.Contains("\"SessionCookie\"", body, StringComparison.Ordinal);
        Assert.Contains("X-CSRF-TOKEN", body, StringComparison.Ordinal);
        using var document = System.Text.Json.JsonDocument.Parse(body);
        System.Text.Json.JsonElement paths = document.RootElement.GetProperty("paths");
        Assert.False(paths.GetProperty("/api/v1/auth/login").GetProperty("post").TryGetProperty("security", out _));
        Assert.True(paths.GetProperty("/api/v1/auth/me").GetProperty("get").TryGetProperty("security", out _));
    }

    [Theory]
    [InlineData("/api/v1/auth/login", "email", "password")]
    [InlineData("/api/v1/auth/register", "displayName", "email", "password")]
    [InlineData("/api/v1/auth/change-password", "currentPassword", "newPassword")]
    [InlineData("/api/v1/workspaces/{workspaceId}/investigations", "context", "description", "impact", "integrationIds", "timeRange", "title")]
    public async Task OpenApiDocument_ShouldDescribeEachRequestBody(string path, params string[] expected)
    {
        using HttpClient client = this._factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development")).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        JsonElement document = await ApiJson.ReadAsync(response);

        string reference = document.GetProperty("paths").GetProperty(path).GetProperty("post").GetProperty("requestBody")
            .GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString()!;
        JsonElement schema = document.GetProperty("components").GetProperty("schemas").GetProperty(reference.Split('/')[^1]);
        Assert.Equal(expected, schema.GetProperty("properties").EnumerateObject().Select(x => x.Name).Order());
    }

    [Fact]
    public async Task OpenApiDocument_ShouldDescribeAnalysis()
    {
        using HttpClient client = this._factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development")).CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        JsonElement paths = (await ApiJson.ReadAsync(response)).GetProperty("paths");

        const string Workspace = "/api/v1/workspaces/{workspaceId}";
        const string Investigation = $"{Workspace}/investigations/{{investigationId}}";
        AssertResponses(paths, $"{Investigation}/result", "get", "200", "401", "404", "409");
        AssertResponses(paths, $"{Investigation}/ai-requests", "get", "200", "401", "404");
        AssertResponses(paths, $"{Investigation}/ai-requests/{{requestId}}", "get", "200", "401", "404");
        AssertResponses(paths, $"{Investigation}/evidence-requests", "get", "200", "401", "404");
        AssertResponses(paths, $"{Workspace}/ai-settings", "get", "200", "401", "404");
        AssertResponses(paths, $"{Workspace}/ai-settings", "put", "200", "400", "401", "403", "404");
    }

    private static void AssertResponses(JsonElement paths, string path, string method, params string[] expected) =>
        Assert.Superset(
            expected.ToHashSet(),
            paths.GetProperty(path).GetProperty(method).GetProperty("responses").EnumerateObject().Select(x => x.Name).ToHashSet()
        );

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
