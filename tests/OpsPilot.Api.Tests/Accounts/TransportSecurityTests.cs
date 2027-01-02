using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class TransportSecurityTests : IClassFixture<InvestigationApiFactory>
{
    private const string Proxy = "10.0.0.1";
    private const string Stranger = "203.0.113.9";
    private const string Plain = "http://opspilot.test";

    private readonly InvestigationApiFactory _factory;

    public TransportSecurityTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Theory]
    [InlineData("GET", "/api/v1/auth/antiforgery")]
    [InlineData("GET", "/api/v1/auth/me")]
    [InlineData("POST", "/api/v1/auth/login")]
    [InlineData("GET", "/anything")]
    public async Task Request_ShouldBeRefusedWithoutRedirect_WhenPlainHttpInProduction(string method, string path)
    {
        using var browser = new Browser(this._factory, Plain);

        using HttpResponseMessage response = await browser.SendAsync(new HttpMethod(method), path);

        await AssertRefusedAsync(response);
        Assert.Null(response.Headers.Location);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_ShouldAnswerOverPlainHttp_InProduction(string path)
    {
        using var browser = new Browser(this._factory, Plain);

        using HttpResponseMessage response = await browser.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("ReverseProxy:TrustedProxies:0", Proxy, Proxy)]
    [InlineData("ReverseProxy:TrustedNetworks:0", "10.0.0.0/24", "10.0.0.200")]
    [InlineData("ReverseProxy:TrustedProxies:0", Proxy, "::ffff:10.0.0.1")]
    public async Task SignIn_ShouldWork_WhenATrustedProxyForwardsHttps(string setting, string value, string peer)
    {
        var seen = new Seen();
        using WebApplicationFactory<Program> factory = this.Behind(seen, (setting, value));
        using var browser = new Browser(factory, Plain);
        Forward(browser, peer);
        browser.Headers["X-Forwarded-Host"] = "attacker.test";

        await browser.SignInAsync(await this._factory.AddUserAsync());
        using HttpResponseMessage me = await browser.MeAsync();

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("https", seen.Scheme);
        Assert.Equal("198.51.100.7", seen.Address);
        Assert.Equal("opspilot.test", seen.Host);
        Assert.True(me.Headers.Contains("Strict-Transport-Security"));
    }

    [Theory]
    [InlineData("1", "198.51.100.7, 10.0.0.2", "10.0.0.2")]
    [InlineData("2", "198.51.100.7, 10.0.0.2", "198.51.100.7")]
    [InlineData("2", "192.0.2.66, 198.51.100.7, 10.0.0.2", "198.51.100.7")]
    [InlineData("2", "192.0.2.66, 198.51.100.7", "198.51.100.7")]
    public async Task ForwardLimit_ShouldFindTheClientBehindTrustedProxiesOnly(string limit, string chain, string client)
    {
        var seen = new Seen();
        using WebApplicationFactory<Program> factory = this.Behind(
            seen,
            ("ReverseProxy:TrustedProxies:0", Proxy),
            ("ReverseProxy:TrustedProxies:1", "10.0.0.2")
        );
        using WebApplicationFactory<Program> limited = factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ReverseProxy:ForwardLimit"] = limit })));
        using var browser = new Browser(limited, Plain);
        Forward(browser, Proxy);
        browser.Headers["X-Forwarded-For"] = chain;

        using HttpResponseMessage response = await browser.GetAsync("/api/v1/auth/antiforgery");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(client, seen.Address);
    }

    [Theory]
    [InlineData("X-Forwarded-Proto", "X-Forwarded-Proto", Proxy, true)]
    [InlineData("X-Forwarded-Proto", "CloudFront-Forwarded-Proto", Proxy, false)]
    [InlineData("CloudFront-Forwarded-Proto", "CloudFront-Forwarded-Proto", Proxy, true)]
    [InlineData("CloudFront-Forwarded-Proto", "X-Forwarded-Proto", Proxy, false)]
    [InlineData("CloudFront-Forwarded-Proto", "CloudFront-Forwarded-Proto", Stranger, false)]
    public async Task ProtocolHeader_ShouldBeTheOnlyOneRead(string setting, string sent, string peer, bool accepted)
    {
        var seen = new Seen();
        using WebApplicationFactory<Program> factory = this.Behind(
            seen,
            ("ReverseProxy:TrustedProxies:0", Proxy),
            ("ReverseProxy:ProtocolHeader", setting)
        );
        using var browser = new Browser(factory, Plain);
        browser.Headers[PeerFilter.Header] = peer;
        browser.Headers["X-Forwarded-For"] = "192.0.2.66, 198.51.100.7";
        browser.Headers[sent] = "https";

        using HttpResponseMessage response = await browser.GetAsync("/api/v1/auth/antiforgery");

        if (!accepted)
        {
            await AssertRefusedAsync(response);
            return;
        }

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("https", seen.Scheme);
        Assert.Equal("198.51.100.7", seen.Address);
    }

    [Theory]
    [InlineData(null, Stranger)]
    [InlineData(null, "127.0.0.1")]
    [InlineData(null, "::1")]
    [InlineData(Proxy, Stranger)]
    [InlineData(Proxy, "127.0.0.1")]
    public async Task ForwardedHeaders_ShouldBeIgnored_WhenTheSenderIsNotTrusted(string? trusted, string peer)
    {
        var seen = new Seen();
        using WebApplicationFactory<Program> factory = trusted is null
            ? this.Behind(seen)
            : this.Behind(seen, ("ReverseProxy:TrustedProxies:0", trusted));
        using var browser = new Browser(factory, Plain);
        Forward(browser, peer);

        using HttpResponseMessage response = await browser.GetAsync("/api/v1/auth/antiforgery");

        await AssertRefusedAsync(response);
        Assert.Equal("http", seen.Scheme);
        Assert.Equal(IPAddress.Parse(peer).ToString(), seen.Address);
    }

    [Fact]
    public async Task Cookies_ShouldBeSecureHostCookies_InProductionWhateverTheSettingsSay()
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:Cookie:SecurePolicy", "None");
            builder.UseSetting("Authentication:Cookie:SameSite", "None");
            builder.UseSetting("Authentication:Cookie:Name", "weak");
        });
        using var browser = new Browser(factory);

        (string auth, string csrf, string device) = await this.SetCookiesAsync(browser);

        (string, string)[] cookies =
            [(auth, Browser.AuthCookie), (csrf, Browser.CsrfCookie), (device, Browser.DeviceCookie)];
        foreach ((string cookie, string name) in cookies)
        {
            string[] parts = Attributes(cookie);
            Assert.StartsWith($"{name}=", parts[0], StringComparison.Ordinal);
            Assert.Equal(["httponly", "path=/", "samesite=lax", "secure"], parts.Skip(1).Order());
        }
    }

    [Theory]
    [InlineData("http://localhost", false)]
    [InlineData("https://localhost", true)]
    public async Task Cookies_ShouldFollowTheRequestScheme_InDevelopment(string address, bool secure)
    {
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development"));
        using var browser = new Browser(factory, address);

        (string auth, string csrf, string device) = await this.SetCookiesAsync(browser);

        string[] expected = secure
            ? ["httponly", "path=/", "samesite=lax", "secure"]
            : ["httponly", "path=/", "samesite=lax"];
        (string, string)[] cookies =
            [(auth, "OpsPilot.Auth"), (csrf, "OpsPilot.Csrf"), (device, "OpsPilot.Device")];
        foreach ((string cookie, string name) in cookies)
        {
            string[] parts = Attributes(cookie);
            Assert.StartsWith($"{name}=", parts[0], StringComparison.Ordinal);
            Assert.Equal(expected, parts.Skip(1).Order());
        }
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        System.Text.Json.JsonElement body = await ApiJson.ReadAsync(response);
        Assert.Equal("General.HttpsRequired", body.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("traceId").GetString()));
    }

    private static void Forward(Browser browser, string peer)
    {
        browser.Headers[PeerFilter.Header] = peer;
        browser.Headers["X-Forwarded-Proto"] = "https";
        browser.Headers["X-Forwarded-For"] = "198.51.100.7";
    }

    private static string[] Attributes(string cookie) =>
        [.. cookie.Split("; ").Where(x => !x.StartsWith("expires=", StringComparison.OrdinalIgnoreCase))];

    private async Task<(string Auth, string Csrf, string Device)> SetCookiesAsync(Browser browser)
    {
        using HttpResponseMessage token = await browser.GetAsync("/api/v1/auth/antiforgery");
        string csrf = Assert.Single(token.Headers.GetValues("Set-Cookie"));
        Guid id = await this._factory.AddUserAsync();
        using HttpResponseMessage login = await browser.LoginAsync(TestAccounts.Email(id));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        string[] cookies = [.. login.Headers.GetValues("Set-Cookie")];
        Assert.Equal(2, cookies.Length);
        string device = Assert.Single(cookies, x => x.Contains("OpsPilot.Device=", StringComparison.Ordinal));
        Assert.Contains("expires=", device, StringComparison.OrdinalIgnoreCase);

        return (Assert.Single(cookies, x => x != device), csrf, device);
    }

    private WebApplicationFactory<Program> Behind(Seen seen, params (string Key, string Value)[] settings) =>
        this._factory.WithWebHostBuilder(builder =>
        {
            foreach ((string key, string value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new PeerFilter(seen)));
        });

    private sealed class Seen
    {
        public string? Scheme { get; set; }

        public string? Host { get; set; }

        public string? Address { get; set; }
    }

    // TestServer has no peer address, which the forwarded headers middleware would let through.
    private sealed class PeerFilter : IStartupFilter
    {
        public const string Header = "X-Test-Peer";

        private readonly Seen _seen;

        public PeerFilter(Seen seen)
        {
            this._seen = seen;
        }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, proceed) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[Header].ToString());
                await proceed(context);
                this._seen.Scheme = context.Request.Scheme;
                this._seen.Host = context.Request.Host.Value;
                this._seen.Address = context.Connection.RemoteIpAddress?.ToString();
            });
            next(app);
        };
    }
}
