using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Investigations;

public sealed class DevelopmentSeedingTests : IClassFixture<InvestigationApiFactory>
{
    private readonly InvestigationApiFactory _factory;

    public DevelopmentSeedingTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Seeding_ShouldNotRun_WhenEnvironmentIsProduction()
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Authentication:Development:Enabled"] = "false" }
            ));
        });
        using HttpClient client = factory.CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        Assert.Equal(0L, await this._factory.ScalarAsync<long>("SELECT count(*) FROM users"));
        Assert.Equal(0L, await this._factory.ScalarAsync<long>("SELECT count(*) FROM workspaces"));
    }
}
