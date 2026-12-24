using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests;

public sealed class HealthEndpointTests : IClassFixture<DatabaseApiFactory>
{
    private readonly DatabaseApiFactory _factory;

    public HealthEndpointTests(DatabaseApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData("/health/live", "self")]
    [InlineData("/health/ready", "self,database,migrations")]
    public async Task Health_ShouldReportEachCheck_WhenHealthy(string path, string checks)
    {
        using HttpClient client = this._factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Healthy", body.GetProperty("status").GetString());
        JsonElement entries = body.GetProperty("entries");
        Assert.Equal(checks.Split(',').Order(), entries.EnumerateObject().Select(entry => entry.Name).Order());
        Assert.All(entries.EnumerateObject(), entry => Assert.Equal("Healthy", entry.Value.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task Health_ShouldFailReadinessOnlyWithoutConnectionDetails_WhenDatabaseIsUnreachable()
    {
        using var unreachable = new ApiFactory();
        using WebApplicationFactory<Program> factory = unreachable.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        using HttpResponseMessage live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        string body = await ready.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("Unhealthy", json.RootElement.GetProperty("entries").GetProperty("database").GetProperty("status").GetString());
        Assert.DoesNotContain("127.0.0.1", body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    [Fact]
    public async Task Health_ShouldNotExposeException_WhenCheckThrows()
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddHealthChecks()
                .AddCheck("throwing", () => throw new InvalidOperationException("canary-secret"))));
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain(
            "canary-secret",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            StringComparison.Ordinal
        );
    }
}
