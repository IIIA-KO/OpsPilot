using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using OpsPilot.Api.Tests.Infrastructure;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class KeyRingTests : IClassFixture<InvestigationApiFactory>
{
    private readonly InvestigationApiFactory _factory;

    public KeyRingTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    public async Task Session_ShouldSurviveARestartOnlyWithTheSameKeyRing(bool sameKeys, HttpStatusCode expected)
    {
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());
        string other = Directory.CreateTempSubdirectory("opspilot-other-keys-").FullName;
        try
        {
            using WebApplicationFactory<Program> restarted = this._factory.WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration(configuration =>
                {
                    if (!sameKeys)
                    {
                        configuration.AddInMemoryCollection(
                            new Dictionary<string, string?> { ["DataProtection:KeysPath"] = other });
                    }
                }));
            using var after = new Browser(restarted);
            after.Cookies[Browser.AuthCookie] = browser.Cookies[Browser.AuthCookie];

            using HttpResponseMessage response = await after.MeAsync();

            Assert.Equal(expected, response.StatusCode);
            Assert.NotEmpty(Directory.GetFiles(this._factory.KeysPath, "key-*.xml"));
        }
        finally
        {
            Directory.Delete(other, recursive: true);
        }
    }

    [Fact]
    public async Task Development_ShouldKeepKeysUnderTheContentRoot_WhenNoPathIsSet()
    {
        string contentRoot = Directory.CreateTempSubdirectory("opspilot-content-").FullName;
        try
        {
            using (WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseContentRoot(contentRoot);
                builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["DataProtection:KeysPath"] = null }));
            }))
            {
                using var browser = new Browser(factory);
                await browser.RefreshTokenAsync();
            }

            Assert.NotEmpty(Directory.GetFiles(Path.Combine(contentRoot, ".keys"), "key-*.xml"));
        }
        finally
        {
            Directory.Delete(contentRoot, recursive: true);
        }
    }
}
