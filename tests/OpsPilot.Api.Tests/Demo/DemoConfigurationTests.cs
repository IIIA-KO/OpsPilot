using System.Net;
using Microsoft.Extensions.Options;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Demo;

public sealed class DemoConfigurationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Authentication:RegistrationEnabled", "true")]
    [InlineData("Security:IntegrationEndpoints:AllowedNetworks:0", "10.0.0.0/8")]
    [InlineData("Security:IntegrationEndpoints:AllowedHosts:0", "internal.example")]
    [InlineData("Demo:IncidentServiceUrl", "demo-telemetry")]
    [InlineData("Demo:PrometheusUrl", "http://user:secret@prometheus:9090")]
    [InlineData("Demo:MaximumInvestigationsPerDay", "0")]
    [InlineData("Demo:KeepInvestigationsHours", "25")]
    [InlineData("Demo:RequestTimeoutSeconds", "0")]
    public void Start_ShouldFail_WhenADemoSettingIsUnsafe(string setting, string value)
    {
        using var factory = new ConfiguredFactory(new()
        {
            ["Demo:Enabled"] = "true",
            [setting] = value,
        });

        OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("Demo:", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DemoEndpoints_ShouldNotExist_WhenDemoIsOff()
    {
        using var factory = new ConfiguredFactory([]);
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

    private sealed class ConfiguredFactory(Dictionary<string, string?> extra) : ApiFactory
    {
        protected override Dictionary<string, string?> Settings()
        {
            Dictionary<string, string?> settings = base.Settings();
            foreach ((string key, string? value) in extra)
            {
                settings[key] = value;
            }

            return settings;
        }
    }
}
