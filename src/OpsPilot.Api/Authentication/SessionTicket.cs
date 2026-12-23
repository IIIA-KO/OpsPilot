using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace OpsPilot.Api.Authentication;

internal static class SessionTicket
{
    private const string KeyItem = "opspilot.session";

    public static string? Key(AuthenticationProperties properties) => properties.GetString(KeyItem);

    extension(HttpContext context)
    {
        public Task SignInSessionAsync(string key, DateTimeOffset issuedAt, DateTimeOffset expiresAt)
        {
            var properties = new AuthenticationProperties { IssuedUtc = issuedAt, ExpiresUtc = expiresAt };
            properties.SetString(KeyItem, key);

            return context.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme)),
                properties
            );
        }

        public async Task<string?> GetSessionKeyAsync()
        {
            AuthenticateResult result = await context.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            return result.Succeeded ? Key(result.Properties!) : null;
        }
    }
}
