using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPilot.Api.Tests.Infrastructure;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure;
using OpsPilot.Testing;
using Serilog;

namespace OpsPilot.Api.Tests.Accounts;

public sealed class SetupTests : IClassFixture<DatabaseApiFactory>
{
    private const string Path = "/api/v1/auth/setup";
    private const string Email = "first@example.test";

    private readonly DatabaseApiFactory _factory;

    public SetupTests(DatabaseApiFactory factory)
    {
        this._factory = factory;
    }

    [Fact]
    public async Task Setup_ShouldCreateTheFirstOwnerOnceWithoutLoggingTheCode()
    {
        var sink = new CollectingSink();
        using WebApplicationFactory<Program> factory = this._factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSerilog(
                configuration => configuration.MinimumLevel.Verbose().WriteTo.Sink(sink),
                preserveStaticLogger: true
            )));
        using var browser = new Browser(factory);
        await browser.RefreshTokenAsync();
        string code = await this.CreateCodeAsync();
        object body = Body(code);

        using HttpResponseMessage without = await browser.SendAsync(HttpMethod.Post, Path, body);
        using HttpResponseMessage incomplete = await browser.PostAsync(Path, new { code });
        using HttpResponseMessage wrong = await browser.PostAsync(Path, Body("AAAAA-AAAAA-AAAAA-AAAAA"));
        using HttpResponseMessage before = await browser.GetAsync(Path);
        using HttpResponseMessage created = await browser.PostAsync(Path, body);
        using HttpResponseMessage again = await browser.PostAsync(Path, body);
        using HttpResponseMessage after = await browser.GetAsync(Path);

        Assert.Equal("General.InvalidAntiforgeryToken", await CodeOfAsync(without));
        Assert.Equal(4, (await ApiJson.ReadAsync(incomplete)).GetProperty("errors").GetArrayLength());
        Assert.Equal((HttpStatusCode.BadRequest, "Accounts.InvalidSetupCode"), (wrong.StatusCode, await CodeOfAsync(wrong)));
        Assert.True((await ApiJson.ReadAsync(before)).GetProperty("available").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, created.StatusCode);
        Assert.False(created.Headers.Contains("Set-Cookie"));
        Assert.Equal((HttpStatusCode.BadRequest, "Accounts.InvalidSetupCode"), (again.StatusCode, await CodeOfAsync(again)));
        Assert.False((await ApiJson.ReadAsync(after)).GetProperty("available").GetBoolean());
        Assert.True(after.Headers.CacheControl!.NoStore);
        using HttpResponseMessage login = await browser.LoginAsync(Email);
        Assert.Equal(
            "Owner",
            (await ApiJson.ReadAsync(login)).GetProperty("workspaces")[0].GetProperty("role").GetString()
        );
        Assert.NotEmpty(sink.Text);
        Assert.DoesNotContain(code, sink.Text);
        Assert.DoesNotContain(TestAccounts.Password, sink.Text);
    }

    private static object Body(string code) =>
        new { code, email = Email, displayName = "First", password = TestAccounts.Password, workspaceName = "Platform team" };

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response) =>
        (await ApiJson.ReadAsync(response)).GetProperty("code").GetString();

    private async Task<string> CreateCodeAsync()
    {
        using WebApplicationFactory<Program> worker = this._factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddAccountProvisioning()));
        await using AsyncServiceScope scope = worker.Services.CreateAsyncScope();
        object? created = (await scope.ServiceProvider.GetRequiredService<ISetupCodeIssuer>()
            .CreateAsync(TestContext.Current.CancellationToken)).Value;

        return Assert.IsType<IssuedSetupCode>(created).Code;
    }
}
