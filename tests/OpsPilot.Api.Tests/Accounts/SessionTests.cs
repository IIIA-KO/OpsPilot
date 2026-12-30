using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;
using OpsPilot.Infrastructure;
using OpsPilot.Infrastructure.Persistence;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class SessionTests : IClassFixture<InvestigationApiFactory>
{
    private const string NewPassword = "a different long password";

    private readonly InvestigationApiFactory _factory;

    public SessionTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_ShouldWorkFromABrowserUsedBefore_WhileTheAccountIsLocked()
    {
        Guid id = await this._factory.AddUserAsync();
        using var known = new Browser(this._factory);
        await known.SignInAsync(id);
        using HttpResponseMessage logout = await known.PostAsync("/api/v1/auth/logout");
        using var stranger = new Browser(this._factory);
        for (int guess = 0; guess < 5; guess++)
        {
            using HttpResponseMessage wrong = await stranger.LoginAsync(TestAccounts.Email(id), "not the password");
        }

        using HttpResponseMessage refused = await stranger.LoginAsync(TestAccounts.Email(id));
        using HttpResponseMessage admitted = await known.LoginAsync(TestAccounts.Email(id));

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.False(stranger.Cookies.ContainsKey(Browser.DeviceCookie));
        Assert.Equal(HttpStatusCode.OK, admitted.StatusCode);
    }

    [Fact]
    public async Task Login_ShouldReturnProfileWithWorkspacesAndSetCookie_WhenCredentialsAreValid()
    {
        Guid id = await this._factory.AddUserAsync(InvestigationApiFactory.WorkspaceOne, WorkspaceRole.Viewer);
        using var browser = new Browser(this._factory);

        using HttpResponseMessage login = await browser.LoginAsync(TestAccounts.Email(id));
        using HttpResponseMessage me = await browser.MeAsync();

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("no-store", login.Headers.CacheControl?.ToString());
        Assert.Equal("no-store", me.Headers.CacheControl?.ToString());
        Assert.Contains(Browser.AuthCookie, browser.Cookies.Keys);
        JsonElement body = await ApiJson.ReadAsync(login);
        Assert.Equal(body.GetRawText(), (await ApiJson.ReadAsync(me)).GetRawText());
        Assert.Equal(["id", "email", "displayName", "workspaces", "demo"], body.EnumerateObject().Select(x => x.Name));
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Equal(TestAccounts.Email(id), body.GetProperty("email").GetString());
        JsonElement workspace = Assert.Single(body.GetProperty("workspaces").EnumerateArray());
        Assert.Equal(["id", "name", "slug", "role"], workspace.EnumerateObject().Select(x => x.Name));
        Assert.Equal(InvestigationApiFactory.WorkspaceOne, workspace.GetProperty("id").GetGuid());
        Assert.Equal("Viewer", workspace.GetProperty("role").GetString());
    }

    [Fact]
    public async Task LoginAndLogout_ShouldWriteAuditRows()
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        browser.Headers["User-Agent"] = "test-agent";
        await browser.SignInAsync(id);

        using HttpResponseMessage logout = await browser.PostAsync("/api/v1/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(
            "Authentication.SignedIn,Authentication.SignedOut",
            await this._factory.ScalarAsync<string>(
                "SELECT string_agg(action, ',' ORDER BY created_at, id) FROM audit_events WHERE actor_user_id = $1 AND user_agent = 'test-agent'",
                id
            )
        );
    }

    [Fact]
    public async Task Logout_ShouldEndTheSessionForACopiedCookieAndClearTheBrowser()
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(id);
        using Browser copy = this.Copy(browser);

        using HttpResponseMessage logout = await browser.PostAsync("/api/v1/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.DoesNotContain(Browser.AuthCookie, browser.Cookies.Keys);
        await AssertSignedOutAsync(copy);
    }

    [Fact]
    public async Task Logout_ShouldReturnUnauthorized_WhenAnonymous()
    {
        using var browser = new Browser(this._factory);

        using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/logout");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_ShouldEndOtherSessionsAndKeepTheCurrentOne()
    {
        Guid id = await this._factory.AddUserAsync();
        using var current = new Browser(this._factory);
        await current.SignInAsync(id);
        using var other = new Browser(this._factory);
        await other.SignInAsync(id);
        using Browser copy = this.Copy(other);

        using HttpResponseMessage response = await ChangeAsync(current, TestAccounts.Password, NewPassword);
        using HttpResponseMessage me = await current.MeAsync();

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        await AssertSignedOutAsync(copy);
        using var fresh = new Browser(this._factory);
        using HttpResponseMessage old = await fresh.LoginAsync(TestAccounts.Email(id));
        using HttpResponseMessage renewed = await fresh.LoginAsync(TestAccounts.Email(id), NewPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_ShouldReplaceTheSessionKey_WhenSucceeding()
    {
        Guid id = await this._factory.AddUserAsync();
        using var current = new Browser(this._factory);
        await current.SignInAsync(id);
        using Browser copy = this.Copy(current);
        Guid sessionId = await this._factory.ScalarAsync<Guid>("SELECT id FROM user_sessions WHERE user_id = $1", id);
        DateTime absolute = await this._factory.ScalarAsync<DateTime>(
            "SELECT absolute_expires_at FROM user_sessions WHERE user_id = $1", id);

        using HttpResponseMessage response = await ChangeAsync(current, TestAccounts.Password, NewPassword);

        Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            x => x.StartsWith(Browser.AuthCookie, StringComparison.Ordinal));
        using HttpResponseMessage me = await current.MeAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        await AssertSignedOutAsync(copy);
        Assert.Equal(sessionId, await this._factory.ScalarAsync<Guid>(
            "SELECT id FROM user_sessions WHERE user_id = $1", id));
        Assert.Equal(absolute, await this._factory.ScalarAsync<DateTime>(
            "SELECT absolute_expires_at FROM user_sessions WHERE user_id = $1", id));
    }

    [Fact]
    public async Task ChangePassword_ShouldSignTheSessionOut_WhenWrongGuessesReachTheLimit()
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(id);

        for (int guess = 0; guess < 5; guess++)
        {
            using HttpResponseMessage wrong = await ChangeAsync(browser, "not the current password", NewPassword);
            Assert.Equal("Accounts.InvalidCurrentPassword", (await ApiJson.ReadAsync(wrong)).GetProperty("code").GetString());
        }

        await AssertSignedOutAsync(browser);
    }

    [Theory]
    [InlineData("not the current password", NewPassword, "Accounts.InvalidCurrentPassword")]
    [InlineData(TestAccounts.Password, "short", "General.Validation")]
    [InlineData(null, NewPassword, "General.Validation")]
    [InlineData(TestAccounts.Password, null, "General.Validation")]
    public async Task ChangePassword_ShouldReturnBadRequest_WhenInputIsNotAcceptable(
        string? currentPassword,
        string? newPassword,
        string code
    )
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(id);

        using HttpResponseMessage response = await ChangeAsync(browser, currentPassword, newPassword);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
        using HttpResponseMessage me = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Theory]
    [InlineData("disabled by the service")]
    [InlineData("user row only")]
    public async Task MeAndChangePassword_ShouldRefuseADisabledUser(string how)
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(id);

        using Browser copy = this.Copy(browser);

        if (how == "disabled by the service")
        {
            string connectionString =
                this._factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("DefaultConnection")!;
            await using ServiceProvider operators = new ServiceCollection()
                .AddPersistence()
                .AddAccountProvisioning()
                .Configure<PersistenceOptions>(options => options.ConnectionString = connectionString)
                .BuildServiceProvider();
            await using AsyncServiceScope scope = operators.CreateAsyncScope();
            Result disabled = await scope.ServiceProvider.GetRequiredService<IAccountProvisioning>()
                .DisableAsync(TestAccounts.Email(id), true, Token);
            Assert.IsType<Success>(disabled.Value);
            Assert.Equal(0L, await this.SessionsAsync(id));
        }
        else
        {
            await this._factory.ExecuteAsync("UPDATE users SET is_active = FALSE WHERE id = $1", id);
        }

        await AssertSignedOutAsync(copy);
        await AssertSignedOutAsync(browser);
        using HttpResponseMessage change = await ChangeAsync(browser, TestAccounts.Password, NewPassword);
        Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);
    }

    [Fact]
    public async Task Login_ShouldReplaceTheSessionTheBrowserHeld_WhenAnotherUserSignsIn()
    {
        Guid first = await this._factory.AddUserAsync();
        Guid second = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(first);
        using Browser copy = this.Copy(browser);

        await browser.SignInAsync(second);
        using HttpResponseMessage me = await browser.MeAsync();

        Assert.Equal(second, (await ApiJson.ReadAsync(me)).GetProperty("id").GetGuid());
        await AssertSignedOutAsync(copy);
        Assert.Equal(0L, await this.SessionsAsync(first));
        Assert.Equal(1L, await this.SessionsAsync(second));
    }

    [Fact]
    public async Task Login_ShouldIssueANewSessionKey_WhenTheSameUserSignsInAgain()
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(id);
        using Browser copy = this.Copy(browser);

        await browser.SignInAsync(id);

        await AssertSignedOutAsync(copy);
        Assert.Equal(1L, await this.SessionsAsync(id));
    }

    [Fact]
    public async Task Login_ShouldKeepTheHeldSession_WhenItFails()
    {
        Guid id = await this._factory.AddUserAsync();
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(id);

        using HttpResponseMessage failed = await browser.PostAsync(
            "/api/v1/auth/login",
            new { email = "nobody@test.invalid", password = TestAccounts.Password }
        );
        using HttpResponseMessage me = await browser.MeAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task Request_ShouldLoseAccessAtOnce_WhenTheMemberIsRemoved()
    {
        Guid id = await this._factory.AddUserAsync(InvestigationApiFactory.WorkspaceOne);
        using var browser = new Browser(this._factory);
        await browser.SignInAsync(id);
        string path = $"/api/v1/workspaces/{InvestigationApiFactory.WorkspaceOne}/investigations";
        using HttpResponseMessage before = await browser.GetAsync(path);

        await this._factory.ExecuteAsync("DELETE FROM workspace_memberships WHERE user_id = $1", id);
        using HttpResponseMessage after = await browser.GetAsync(path);
        using HttpResponseMessage me = await browser.MeAsync();

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
        Assert.Empty((await ApiJson.ReadAsync(me)).GetProperty("workspaces").EnumerateArray());
    }

    [Theory]
    [InlineData("""{}""", "General.Validation")]
    [InlineData("""{"email":"a@b.c"}""", "General.Validation")]
    [InlineData("""{"email":null,"password":null}""", "General.Validation")]
    [InlineData("""{"email":5,"password":"x"}""", "General.BadRequest")]
    [InlineData("""{"email":"a\ud800@b.c","password":"x"}""", "General.BadRequest")]
    [InlineData("""null""", "General.BadRequest")]
    [InlineData("""{"email":""", "General.BadRequest")]
    public async Task Login_ShouldReturnBadRequest_WhenBodyIsNotUsable(string json, string code)
    {
        using var browser = new Browser(this._factory);
        await browser.RefreshTokenAsync();
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await browser.PostAsync("/api/v1/auth/login", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData(321, 20)]
    [InlineData(20, 1025)]
    public async Task Login_ShouldReturnBadRequest_WhenAFieldIsTooLong(int emailLength, int passwordLength)
    {
        using var browser = new Browser(this._factory);

        using HttpResponseMessage response = await browser.LoginAsync(
            new string('e', emailLength),
            new string('p', passwordLength)
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_ShouldFailIdentically_WhenAccountIsUnknownWrongDisabledOrLocked()
    {
        Guid wrong = await this._factory.AddUserAsync();
        Guid disabled = await this._factory.AddUserAsync();
        Guid locked = await this._factory.AddUserAsync();
        await this._factory.ExecuteAsync("UPDATE users SET is_active = FALSE WHERE id = $1", disabled);
        await this._factory.ExecuteAsync("UPDATE users SET lockout_end = now() + interval '1 hour' WHERE id = $1", locked);
        (string Email, string Password)[] attempts =
        [
            ("unknown@test.invalid", TestAccounts.Password),
            (TestAccounts.Email(wrong), "not the current password"),
            (TestAccounts.Email(disabled), TestAccounts.Password),
            (TestAccounts.Email(locked), TestAccounts.Password),
        ];

        List<string> answers = [];
        foreach ((string email, string password) in attempts)
        {
            using var browser = new Browser(this._factory);
            using HttpResponseMessage response = await browser.LoginAsync(email, password);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            JsonElement body = await ApiJson.ReadAsync(response);
            Assert.Equal("Accounts.InvalidCredentials", body.GetProperty("code").GetString());
            answers.Add(string.Join(
                '\n',
                body.EnumerateObject().Where(x => x.Name != "traceId").Select(x => $"{x.Name}={x.Value}")
                    .Concat(response.Headers.Concat(response.Content.Headers)
                        .Where(x => x.Key != "Content-Length")
                        .Select(x => $"{x.Key}: {string.Join(',', x.Value)}")
                        .Order())
            ));
        }

        Assert.Single(answers.Distinct());
        Assert.DoesNotContain("Set-Cookie", answers[0], StringComparison.OrdinalIgnoreCase);
    }

    private static async Task AssertSignedOutAsync(Browser browser)
    {
        using HttpResponseMessage response = await browser.MeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("General.Unauthorized", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
        Assert.Null(response.Headers.Location);
    }

    private static Task<HttpResponseMessage> ChangeAsync(Browser browser, string? currentPassword, string? newPassword) =>
        browser.PostAsync("/api/v1/auth/change-password", new { currentPassword, newPassword });

    private Browser Copy(Browser source)
    {
        var copy = new Browser(this._factory);
        foreach ((string name, string value) in source.Cookies)
        {
            copy.Cookies[name] = value;
        }

        return copy;
    }

    private Task<long> SessionsAsync(Guid userId) =>
        this._factory.ScalarAsync<long>("SELECT count(*) FROM user_sessions WHERE user_id = $1", userId);
}
