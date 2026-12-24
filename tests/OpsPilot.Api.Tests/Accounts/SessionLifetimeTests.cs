using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Abstractions;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class SessionLifetimeTests : IClassFixture<InvestigationApiFactory>
{
    private readonly InvestigationApiFactory _factory;

    public SessionLifetimeTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Session_ShouldExpire_WhenIdleForTheWholeLifetime()
    {
        using WebApplicationFactory<Program> factory = this.WithClock(out ControllableTimeProvider clock);
        using var browser = new Browser(factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());

        clock.Advance(TimeSpan.FromMinutes(61));
        using HttpResponseMessage response = await browser.MeAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Session_ShouldBeRenewedOnlyAfterHalfOfTheIdleLifetime()
    {
        using WebApplicationFactory<Program> factory = this.WithClock(out ControllableTimeProvider clock);
        using var browser = new Browser(factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());
        string issued = browser.Cookies[Browser.AuthCookie];

        clock.Advance(TimeSpan.FromMinutes(29));
        using HttpResponseMessage early = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.OK, early.StatusCode);
        Assert.False(early.Headers.Contains("Set-Cookie"));

        clock.Advance(TimeSpan.FromMinutes(2));
        using HttpResponseMessage late = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.OK, late.StatusCode);
        Assert.NotEqual(issued, browser.Cookies[Browser.AuthCookie]);
        AuthenticationTicket first = Tickets.Read(factory, issued);
        AuthenticationTicket renewed = Tickets.Read(factory, browser.Cookies[Browser.AuthCookie]);
        Assert.Empty(first.Principal.Claims);
        Assert.Empty(renewed.Principal.Claims);
        Assert.Equal(SessionTicket.Key(first.Properties), SessionTicket.Key(renewed.Properties));
        Assert.Equal("no-store", late.Headers.CacheControl?.ToString());

        clock.Advance(TimeSpan.FromMinutes(45));
        using HttpResponseMessage afterOriginalExpiry = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.OK, afterOriginalExpiry.StatusCode);
    }

    [Fact]
    public async Task Session_ShouldEndAtTheAbsoluteCap_WhenUsedContinuously()
    {
        using WebApplicationFactory<Program> factory = this.WithClock(
            out ControllableTimeProvider clock,
            ("Authentication:Cookie:AbsoluteExpirationHours", "2"));
        using var browser = new Browser(factory);
        Guid id = await this._factory.AddUserAsync();
        await browser.SignInAsync(id);

        for (int i = 0; i < 2; i++)
        {
            clock.Advance(TimeSpan.FromMinutes(40));
            using HttpResponseMessage used = await browser.MeAsync();
            Assert.Equal(HttpStatusCode.OK, used.StatusCode);
        }

        clock.Advance(TimeSpan.FromMinutes(35));
        using HttpResponseMessage nearTheCap = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.OK, nearTheCap.StatusCode);
        Assert.False(nearTheCap.Headers.Contains("Set-Cookie"));
        Assert.True(await this._factory.ScalarAsync<bool>(
            "SELECT expires_at = absolute_expires_at FROM user_sessions WHERE user_id = $1", id));

        clock.Advance(TimeSpan.FromMinutes(6));
        using HttpResponseMessage pastTheCap = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, pastTheCap.StatusCode);
    }

    [Fact]
    public async Task Session_ShouldNotBeRenewed_WhenSlidingExpirationIsOff()
    {
        using WebApplicationFactory<Program> factory = this.WithClock(
            out ControllableTimeProvider clock,
            ("Authentication:Cookie:SlidingExpiration", "false"));
        using var browser = new Browser(factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());

        clock.Advance(TimeSpan.FromMinutes(45));
        using HttpResponseMessage used = await browser.MeAsync();
        clock.Advance(TimeSpan.FromMinutes(16));
        using HttpResponseMessage expired = await browser.MeAsync();

        Assert.Equal(HttpStatusCode.OK, used.StatusCode);
        Assert.False(used.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task Logout_ShouldOnlyClearTheCookie_WhenRenewalIsDue()
    {
        using WebApplicationFactory<Program> factory = this.WithClock(out ControllableTimeProvider clock);
        using var browser = new Browser(factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());

        clock.Advance(TimeSpan.FromMinutes(40));
        using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        string cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith($"{Browser.AuthCookie}=;", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ChangePassword_ShouldSetOnlyTheNewKey_WhenRenewalIsDue()
    {
        using WebApplicationFactory<Program> factory = this.WithClock(out ControllableTimeProvider clock);
        using var browser = new Browser(factory);
        await browser.SignInAsync(await this._factory.AddUserAsync());
        string? oldKey = SessionTicket.Key(Tickets.Read(factory, browser.Cookies[Browser.AuthCookie]).Properties);

        clock.Advance(TimeSpan.FromMinutes(40));
        using HttpResponseMessage response = await browser.PostAsync(
            "/api/v1/auth/change-password",
            new { currentPassword = TestAccounts.Password, newPassword = "a replacement password" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            x => x.StartsWith($"{Browser.AuthCookie}=", StringComparison.Ordinal)
        );
        string? newKey = SessionTicket.Key(Tickets.Read(factory, browser.Cookies[Browser.AuthCookie]).Properties);
        Assert.NotEqual(oldKey, newKey);
        using HttpResponseMessage me = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Renewal_ShouldNotReviveTheSession_WhenALogoutWinsTheRace()
    {
        var race = new Race();
        using WebApplicationFactory<Program> factory = this.WithClock(out ControllableTimeProvider clock, race);
        using var browser = new Browser(factory);
        Guid id = await this._factory.AddUserAsync();
        await browser.SignInAsync(id);
        clock.Advance(TimeSpan.FromMinutes(40));
        race.AfterFind = () => this._factory.ExecuteAsync("DELETE FROM user_sessions WHERE user_id = $1", id);

        using HttpResponseMessage response = await browser.MeAsync();

        Assert.Equal(1, race.Renewals);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(0L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM user_sessions WHERE user_id = $1", id));
    }

    private WebApplicationFactory<Program> WithClock(
        out ControllableTimeProvider clock,
        params (string Key, string Value)[] settings
    ) => this.WithClock(out clock, null, settings);

    private WebApplicationFactory<Program> WithClock(
        out ControllableTimeProvider clock,
        Race? race,
        params (string Key, string Value)[] settings
    )
    {
        var time = new ControllableTimeProvider(DateTimeOffset.UtcNow);
        clock = time;
        WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
        {
            foreach ((string key, string value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(time);
                if (race is null)
                {
                    return;
                }

                Type store = services.Single(x => x.ServiceType == typeof(ISessionStore)).ImplementationType!;
                services.AddScoped<ISessionStore>(provider =>
                    new RacingSessionStore((ISessionStore)ActivatorUtilities.CreateInstance(provider, store), race));
            });
        });

        return factory;
    }

    private sealed class Race
    {
        public Func<Task>? AfterFind { get; set; }

        public int Renewals { get; set; }
    }

    private sealed class RacingSessionStore : ISessionStore
    {
        private readonly ISessionStore _inner;
        private readonly Race _race;

        public RacingSessionStore(ISessionStore inner, Race race)
        {
            this._inner = inner;
            this._race = race;
        }

        public Task<IssuedSession?> SignInAsync(
            NewSession session,
            string? replacedKey,
            ClientInfo? client,
            CancellationToken cancellationToken
        ) => this._inner.SignInAsync(session, replacedKey, client, cancellationToken);

        public async Task<ActiveSession?> FindActiveAsync(string key, CancellationToken cancellationToken)
        {
            ActiveSession? session = await this._inner.FindActiveAsync(key, cancellationToken);
            if (this._race.AfterFind is { } action)
            {
                await action();
            }

            return session;
        }

        public Task<DateTimeOffset?> RenewAsync(string key, DateTimeOffset expiresAt, CancellationToken cancellationToken)
        {
            this._race.Renewals++;

            return this._inner.RenewAsync(key, expiresAt, cancellationToken);
        }

        public Task<bool> SignOutAsync(string key, ClientInfo? client, CancellationToken cancellationToken) =>
            this._inner.SignOutAsync(key, client, cancellationToken);

        public Task<int> DeleteOthersAsync(Guid userId, Guid keptSessionId, CancellationToken cancellationToken) =>
            this._inner.DeleteOthersAsync(userId, keptSessionId, cancellationToken);

        public Task<int> DeleteAllAsync(Guid userId, CancellationToken cancellationToken) =>
            this._inner.DeleteAllAsync(userId, cancellationToken);

        public Task<int> RemoveExpiredAsync(CancellationToken cancellationToken) =>
            this._inner.RemoveExpiredAsync(cancellationToken);
    }
}
