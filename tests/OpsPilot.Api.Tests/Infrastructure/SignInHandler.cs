using System.Net.Http.Json;
using System.Text.Json;
using OpsPilot.Testing;

namespace OpsPilot.Api.Tests.Infrastructure;

internal sealed class SignInHandler : DelegatingHandler
{
    private readonly string _email;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;

    public SignInHandler(string email)
    {
        this._email = email;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        await this._gate.WaitAsync(cancellationToken);
        try
        {
            this._token ??= await this.SignInAsync(request.RequestUri!, cancellationToken);
        }
        finally
        {
            this._gate.Release();
        }

        if (request.Method != HttpMethod.Get)
        {
            request.Headers.Add("X-CSRF-TOKEN", this._token);
        }

        return await base.SendAsync(request, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._gate.Dispose();
        }

        base.Dispose(disposing);
    }

    private async Task<string> SignInAsync(Uri target, CancellationToken cancellationToken)
    {
        using var login = new HttpRequestMessage(HttpMethod.Post, new Uri(target, "/api/v1/auth/login"))
        {
            Content = JsonContent.Create(new { email = this._email, password = TestAccounts.Password }),
        };
        login.Headers.Add("X-CSRF-TOKEN", await this.TokenAsync(target, cancellationToken));
        using HttpResponseMessage response = await base.SendAsync(login, cancellationToken);
        response.EnsureSuccessStatusCode();

        // The token is bound to the user, so the anonymous one is no longer valid.
        return await this.TokenAsync(target, cancellationToken);
    }

    private async Task<string> TokenAsync(Uri target, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(target, "/api/v1/auth/antiforgery"));
        using HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);

        return body.GetProperty("token").GetString()!;
    }
}
