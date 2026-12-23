using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class RegistrationTests : IClassFixture<InvestigationApiFactory>
{
    private readonly InvestigationApiFactory _factory;

    public RegistrationTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Register_ShouldBeForbidden_WhenNotEnabled()
    {
        using var browser = new Browser(this._factory);
        await browser.RefreshTokenAsync();
        string email = NewEmail();

        using HttpResponseMessage response = await RegisterAsync(browser, email);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Accounts.RegistrationDisabled", (await ApiJson.ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal(0L, await this.UsersAsync(email));
    }

    [Fact]
    public async Task Register_ShouldAnswerTheSameForNewAndTakenEmails()
    {
        using WebApplicationFactory<Program> factory = this.Enabled();
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();
        string email = NewEmail();

        using HttpResponseMessage created = await RegisterAsync(browser, email);
        using HttpResponseMessage taken = await RegisterAsync(browser, email.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, taken.StatusCode);
        Assert.Empty(await created.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await taken.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.Equal(Headers(created), Headers(taken));
        Assert.False(created.Headers.Contains("Set-Cookie"));
        Assert.Equal(1L, await this.UsersAsync(email));
        Assert.Equal(1L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM audit_events a JOIN users u ON u.id = a.resource_id WHERE u.email = $1 AND a.action = 'Account.Created'",
            email
        ));
        Assert.Equal(0L, await this._factory.ScalarAsync<long>(
            "SELECT count(*) FROM workspace_memberships m JOIN users u ON u.id = m.user_id WHERE u.email = $1",
            email
        ));
        using HttpResponseMessage me = await browser.MeAsync();
        using HttpResponseMessage login = await browser.LoginAsync(email, TestAccounts.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Theory]
    [InlineData(null, "Name", TestAccounts.Password, "Accounts.InvalidEmail")]
    [InlineData("not-an-address", "Name", TestAccounts.Password, "Accounts.InvalidEmail")]
    [InlineData("a@test.invalid", null, TestAccounts.Password, "Accounts.InvalidDisplayName")]
    [InlineData("a@test.invalid", "   ", TestAccounts.Password, "Accounts.InvalidDisplayName")]
    [InlineData("a@test.invalid", "Name", null, "Accounts.InvalidPassword")]
    [InlineData("a@test.invalid", "Name", "short", "Accounts.PasswordTooShort")]
    public async Task Register_ShouldReturnBadRequest_WhenAFieldIsNotAcceptable(
        string? email,
        string? displayName,
        string? password,
        string expected
    )
    {
        using WebApplicationFactory<Program> factory = this.Enabled();
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();

        using HttpResponseMessage response = await browser.PostAsync(
            "/api/v1/auth/register",
            new { email, displayName, password }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement body = await ApiJson.ReadAsync(response);
        string? code = body.TryGetProperty("errors", out JsonElement errors)
            ? errors[0].GetProperty("code").GetString()
            : body.GetProperty("code").GetString();
        Assert.Equal(expected, code);
    }

    [Theory]
    [InlineData(321, 5, 20)]
    [InlineData(5, 151, 20)]
    [InlineData(5, 5, 1025)]
    public async Task Register_ShouldReturnBadRequest_WhenAFieldIsTooLong(int email, int name, int password)
    {
        using WebApplicationFactory<Program> factory = this.Enabled();
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();

        using HttpResponseMessage response = await browser.PostAsync(
            "/api/v1/auth/register",
            new
            {
                email = new string('e', email) + "@test.invalid",
                displayName = new string('n', name),
                password = new string('p', password),
            }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static string NewEmail() => $"{Guid.NewGuid():N}@test.invalid";

    private static Task<HttpResponseMessage> RegisterAsync(Browser browser, string email) =>
        browser.PostAsync(
            "/api/v1/auth/register",
            new { email, displayName = "New person", password = TestAccounts.Password }
        );

    private static string Headers(HttpResponseMessage response) =>
        string.Join('\n', response.Headers.Concat(response.Content.Headers)
            .Select(x => $"{x.Key}: {string.Join(',', x.Value)}")
            .Order());

    private WebApplicationFactory<Program> Enabled() =>
        this._factory.WithWebHostBuilder(builder => builder.UseSetting("Authentication:RegistrationEnabled", "true"));

    private Task<long> UsersAsync(string email) =>
        this._factory.ScalarAsync<long>("SELECT count(*) FROM users WHERE email = $1", email);
}
