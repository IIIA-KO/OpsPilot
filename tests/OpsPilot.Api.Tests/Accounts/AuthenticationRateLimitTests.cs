using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class AuthenticationRateLimitTests : IClassFixture<InvestigationApiFactory>
{
    private const string PeerHeader = "X-Test-Peer";
    private const string Proxy = "10.0.0.1";

    private readonly InvestigationApiFactory _factory;

    public AuthenticationRateLimitTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Login_ShouldBeLimitedPerAddressBeforeThePasswordIsChecked()
    {
        using WebApplicationFactory<Program> factory = this.Limited();
        using Browser browser = await ClientAsync(factory, "203.0.113.1");
        Guid id = await this._factory.AddUserAsync();

        for (int i = 0; i < 2; i++)
        {
            browser.Headers["X-Forwarded-For"] = $"198.51.100.{i}";
            using HttpResponseMessage allowed = await AttemptAsync(browser, id);
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        browser.Headers["X-Forwarded-For"] = "198.51.100.200";
        using HttpResponseMessage limited = await AttemptAsync(browser, id);
        using HttpResponseMessage registration = await browser.PostAsync("/api/v1/auth/register", new { });
        using Browser elsewhere = await ClientAsync(factory, "203.0.113.2");
        using HttpResponseMessage otherAddress = await AttemptAsync(elsewhere, id);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("General.RateLimitExceeded", (await ApiJson.ReadAsync(limited)).GetProperty("code").GetString());
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.TooManyRequests, registration.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, otherAddress.StatusCode);
        Assert.Equal(3L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM audit_events WHERE action = 'Authentication.Failed' AND resource_id = $1", id));
    }

    [Fact]
    public async Task Login_ShouldPartitionByTheForwardedAddress_WhenTheProxyIsTrusted()
    {
        using WebApplicationFactory<Program> factory = this.Limited(("ReverseProxy:TrustedProxies:0", Proxy));
        using Browser browser = await ClientAsync(factory, Proxy);
        Guid id = await this._factory.AddUserAsync();

        List<HttpStatusCode> statuses = [];
        foreach (string address in (string[])["198.51.100.1", "198.51.100.1", "198.51.100.1", "198.51.100.2"])
        {
            browser.Headers["X-Forwarded-For"] = address;
            using HttpResponseMessage response = await AttemptAsync(browser, id);
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(
            [HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.Unauthorized],
            statuses
        );
    }

    [Fact]
    public async Task ChangePassword_ShouldBeLimitedPerUser()
    {
        using WebApplicationFactory<Program> factory = this.Limited();
        using Browser first = await ClientAsync(factory, "203.0.113.3");
        using Browser second = await ClientAsync(factory, "203.0.113.4");
        await first.SignInAsync(await this._factory.AddUserAsync());
        await second.SignInAsync(await this._factory.AddUserAsync());
        var wrong = new { currentPassword = "not the current password", newPassword = "a different long password" };

        for (int i = 0; i < 2; i++)
        {
            first.Headers[PeerHeader] = $"203.0.113.{10 + i}";
            using HttpResponseMessage allowed = await first.PostAsync("/api/v1/auth/change-password", wrong);
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        using HttpResponseMessage limited = await first.PostAsync("/api/v1/auth/change-password", wrong);
        second.Headers[PeerHeader] = first.Headers[PeerHeader];
        using HttpResponseMessage otherUser = await second.PostAsync("/api/v1/auth/change-password", wrong);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.BadRequest, otherUser.StatusCode);
    }

    [Fact]
    public async Task Setup_ShouldBeLimitedPerAddress()
    {
        using WebApplicationFactory<Program> factory = this.Limited(("RateLimiting:SetupStatus:PermitLimit", "3"));
        using Browser browser = await ClientAsync(factory, "203.0.113.5");
        using Browser elsewhere = await ClientAsync(factory, "203.0.113.6");

        List<HttpStatusCode> reads = [];
        List<HttpStatusCode> attempts = [];
        for (int i = 0; i < 4; i++)
        {
            using HttpResponseMessage read = await browser.GetAsync("/api/v1/auth/setup");
            using HttpResponseMessage attempt = await browser.PostAsync("/api/v1/auth/setup", new { });
            reads.Add(read.StatusCode);
            attempts.Add(attempt.StatusCode);
        }

        using HttpResponseMessage otherAddress = await elsewhere.GetAsync("/api/v1/auth/setup");

        Assert.Equal(
            [HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests],
            reads
        );
        Assert.Equal(
            [HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests],
            attempts
        );
        Assert.Equal(HttpStatusCode.OK, otherAddress.StatusCode);
    }

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff:ffff:ffff:ffff", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("::ffff:192.0.2.1", "192.0.2.1", true)]
    [InlineData("::ffff:192.0.2.1", "::ffff:192.0.2.2", false)]
    [InlineData("192.0.2.1", "192.0.2.2", false)]
    public void AddressPartition_ShouldGroupIpv6ByPrefixAndKeepIpv4Apart(string first, string second, bool same)
    {
        Assert.Equal(
            same,
            RateLimitingExtensions.AddressPartition(IPAddress.Parse(first))
                == RateLimitingExtensions.AddressPartition(IPAddress.Parse(second))
        );
    }

    private static async Task<Browser> ClientAsync(WebApplicationFactory<Program> factory, string peer)
    {
        var browser = new Browser(factory);
        browser.Headers[PeerHeader] = peer;
        await browser.RefreshTokenAsync();

        return browser;
    }

    private static Task<HttpResponseMessage> AttemptAsync(Browser browser, Guid userId) =>
        browser.PostAsync(
            "/api/v1/auth/login",
            new { email = TestAccounts.Email(userId), password = "not the current password" }
        );

    private WebApplicationFactory<Program> Limited(params (string Key, string Value)[] settings) =>
        this._factory.WithWebHostBuilder(builder =>
        {
            // Added after the factory's own values, which a host setting would not override.
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["RateLimiting:Authentication:PermitLimit"] = "2" }));
            foreach ((string key, string value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new PeerFilter()));
        });

    private sealed class PeerFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, proceed) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[PeerHeader].ToString());

                return proceed(context);
            });
            next(app);
        };
    }
}
