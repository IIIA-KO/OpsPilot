using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Authentication;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Testing;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class CredentialLoggingTests : IClassFixture<InvestigationApiFactory>
{
    private const string WrongPassword = "sentinel wrong password";
    private const string NewPassword = "sentinel replacement password";

    private readonly InvestigationApiFactory _factory;

    public CredentialLoggingTests(InvestigationApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task LogsAndBodies_ShouldHoldNoPasswordCookieOrSessionKey()
    {
        var sink = new CollectingSink();
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSerilog(
                configuration => configuration.MinimumLevel.Verbose().WriteTo.Sink(sink),
                preserveStaticLogger: true
            )));
        using var browser = new Browser(factory);
        Guid id = await this._factory.AddUserAsync();
        List<string> bodies = [];
        List<string> secrets = [TestAccounts.Password, WrongPassword, NewPassword];

        async Task RecordAsync(HttpResponseMessage response, HttpStatusCode expected, bool tokenBody = false)
        {
            using (response)
            {
                Assert.Equal(expected, response.StatusCode);
                if (!tokenBody)
                {
                    bodies.Add(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                }

                secrets.AddRange(browser.Cookies.Values);
                if (browser.Token is { } token)
                {
                    secrets.Add(token);
                }
            }
        }

        await RecordAsync(await browser.LoginAsync(TestAccounts.Email(id), WrongPassword), HttpStatusCode.Unauthorized);
        await RecordAsync(await browser.LoginAsync(TestAccounts.Email(id)), HttpStatusCode.OK);
        string? sessionKey = SessionTicket.Key(Tickets.Read(factory, browser.Cookies[Browser.AuthCookie]).Properties);
        Assert.False(string.IsNullOrEmpty(sessionKey));
        secrets.Add(sessionKey);
        await browser.RefreshTokenAsync();
        await RecordAsync(await browser.MeAsync(), HttpStatusCode.OK);
        await RecordAsync(
            await browser.PostAsync(
                "/api/v1/auth/change-password",
                new { currentPassword = WrongPassword, newPassword = NewPassword }
            ),
            HttpStatusCode.BadRequest
        );
        await RecordAsync(
            await browser.PostAsync(
                "/api/v1/auth/change-password",
                new { currentPassword = TestAccounts.Password, newPassword = NewPassword }
            ),
            HttpStatusCode.NoContent
        );
        secrets.Add(SessionTicket.Key(Tickets.Read(factory, browser.Cookies[Browser.AuthCookie]).Properties)!);
        await RecordAsync(
            await browser.SendAsync(HttpMethod.Post, "/api/v1/auth/logout", token: "not-a-token"),
            HttpStatusCode.BadRequest
        );
        await RecordAsync(await browser.PostAsync("/api/v1/auth/logout"), HttpStatusCode.NoContent);

        string logs = sink.Text;
        Assert.Contains("/api/v1/auth/login", logs, StringComparison.Ordinal);
        Assert.Contains("user_sessions", logs, StringComparison.Ordinal);
        Assert.All(secrets.Distinct(), secret =>
        {
            Assert.DoesNotContain(secret, logs, StringComparison.Ordinal);
            Assert.All(bodies, body => Assert.DoesNotContain(secret, body, StringComparison.Ordinal));
        });
    }

    [Theory]
    [InlineData("users", "/api/v1/auth/login")]
    [InlineData("audit_events", "/api/v1/auth/login")]
    public async Task Logs_ShouldHoldNoSubmittedEmail_WhenTheDatabaseFailsDuringSignIn(string table, string path)
    {
        const string Unknown = "sentinel.unknown@example.test";
        var sink = new CollectingSink();
        using WebApplicationFactory<Program> factory = this.LoggingTo(sink);
        using var browser = new Browser(factory);
        string known = TestAccounts.Email(await this._factory.AddUserAsync());
        await browser.RefreshTokenAsync();
        await this._factory.ExecuteAsync($"ALTER TABLE {table} RENAME TO {table}_gone");
        try
        {
            foreach (string email in new[] { Unknown, known })
            {
                using HttpResponseMessage response =
                    await browser.PostAsync(path, new { email, password = WrongPassword });
                Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            }
        }
        finally
        {
            await this._factory.ExecuteAsync($"ALTER TABLE {table}_gone RENAME TO {table}");
        }

        string logs = sink.Text;
        Assert.Contains(table, logs, StringComparison.Ordinal);
        Assert.DoesNotContain(Unknown, logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(known, logs, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Logs_ShouldHoldNoSubmittedEmail_WhenSigningInAndRegistering()
    {
        const string Unknown = "sentinel.nobody@example.test";
        const string Registered = "sentinel.registered@example.test";
        var sink = new CollectingSink();
        using WebApplicationFactory<Program> factory = this.LoggingTo(sink, "true");
        using var browser = new Browser(factory);
        string known = TestAccounts.Email(await this._factory.AddUserAsync());
        await browser.RefreshTokenAsync();

        using HttpResponseMessage unknown = await browser.LoginAsync(Unknown, WrongPassword);
        using HttpResponseMessage wrong = await browser.LoginAsync(known, WrongPassword);
        using HttpResponseMessage right = await browser.LoginAsync(known);
        await browser.RefreshTokenAsync();
        using HttpResponseMessage registration = await browser.PostAsync(
            "/api/v1/auth/register",
            new { email = Registered, displayName = "Sentinel", password = NewPassword });

        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        Assert.True(registration.IsSuccessStatusCode);
        string logs = sink.Text;
        Assert.All(
            new[] { Unknown, Registered, known },
            email => Assert.DoesNotContain(email, logs, StringComparison.OrdinalIgnoreCase));
    }

    private WebApplicationFactory<Program> LoggingTo(CollectingSink sink, string registration = "false") =>
        this._factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:RegistrationEnabled", registration);
            builder.ConfigureTestServices(services => services.AddSerilog(
                configuration => configuration.MinimumLevel.Verbose().WriteTo.Sink(sink),
                preserveStaticLogger: true
            ));
        });

    // No redaction, so that the assertions test what the code logs and not what a filter removes.
    private sealed class CollectingSink : ILogEventSink
    {
        private readonly StringBuilder _text = new();
        private readonly Lock _gate = new();

        public string Text
        {
            get
            {
                lock (this._gate)
                {
                    return this._text.ToString();
                }
            }
        }

        public void Emit(LogEvent logEvent)
        {
            lock (this._gate)
            {
                this._text.AppendLine(logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture));
                foreach ((string name, LogEventPropertyValue value) in logEvent.Properties)
                {
                    this._text.Append(name).Append('=').AppendLine(value.ToString());
                }

                this._text.AppendLine(logEvent.Exception?.ToString());
            }
        }
    }
}
