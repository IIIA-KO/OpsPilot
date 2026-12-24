using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Infrastructure;

internal sealed class Browser : IDisposable
{
    public const string AuthCookie = "__Host-OpsPilot.Auth";
    public const string CsrfCookie = "__Host-OpsPilot.Csrf";

    public const string DeviceCookie = "__Host-OpsPilot.Device";

    private readonly HttpClient _client;

    public Browser(WebApplicationFactory<Program> factory, string baseAddress = "https://localhost")
    {
        this._client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(baseAddress),
            HandleCookies = false,
            AllowAutoRedirect = false,
        });
    }

    public Dictionary<string, string> Cookies { get; } = [];

    public Dictionary<string, string> Headers { get; } = [];

    public string? Token { get; private set; }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        object? body = null,
        string? token = null
    )
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = body as HttpContent ?? JsonContent.Create(body);
        }

        foreach ((string name, string value) in this.Headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (token is not null)
        {
            request.Headers.Add("X-CSRF-TOKEN", token);
        }

        if (this.Cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", this.Cookies.Select(x => $"{x.Key}={x.Value}")));
        }

        HttpResponseMessage response = await this._client.SendAsync(request, Cancellation);
        this.Store(response);

        return response;
    }

    public Task<HttpResponseMessage> GetAsync(string path) => this.SendAsync(HttpMethod.Get, path);

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) =>
        this.SendAsync(HttpMethod.Post, path, body, this.Token);

    public Task<HttpResponseMessage> MeAsync() => this.GetAsync("/api/v1/auth/me");

    public async Task<string> RefreshTokenAsync()
    {
        using HttpResponseMessage response = await this.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        this.Token = (await ApiJson.ReadAsync(response)).GetProperty("token").GetString()!;

        return this.Token;
    }

    public async Task<HttpResponseMessage> LoginAsync(string email, string password = TestAccounts.Password)
    {
        await this.RefreshTokenAsync();

        return await this.PostAsync("/api/v1/auth/login", new { email, password });
    }

    public async Task SignInAsync(Guid userId, string password = TestAccounts.Password)
    {
        using HttpResponseMessage response = await this.LoginAsync(TestAccounts.Email(userId), password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await this.RefreshTokenAsync();
    }

    public void Dispose() => this._client.Dispose();

    private void Store(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? values))
        {
            return;
        }

        foreach (string value in values)
        {
            string pair = value.Split(';')[0];
            int separator = pair.IndexOf('=', StringComparison.Ordinal);
            string name = pair[..separator];
            if (separator == pair.Length - 1)
            {
                this.Cookies.Remove(name);
            }
            else
            {
                this.Cookies[name] = pair[(separator + 1)..];
            }
        }
    }
}

internal static class Tickets
{
    public static AuthenticationTicket Read(WebApplicationFactory<Program> factory, string cookie) =>
        factory.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme)
            .TicketDataFormat.Unprotect(cookie)!;
}
