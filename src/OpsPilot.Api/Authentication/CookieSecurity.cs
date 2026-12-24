using Microsoft.AspNetCore.Http;

namespace OpsPilot.Api.Authentication;

internal static class CookieSecurity
{
    public const string AuthenticationName = "OpsPilot.Auth";
    public const string AntiforgeryName = "OpsPilot.Csrf";
    public const string DeviceName = "OpsPilot.Device";
    public const string AntiforgeryHeader = "X-CSRF-TOKEN";

    // Derived from the environment only, so no setting can weaken a cookie.
    public static string Name(IHostEnvironment environment, string name) =>
        environment.IsDevelopment() ? name : $"__Host-{name}";

    public static void Apply(CookieBuilder cookie, IHostEnvironment environment, string name)
    {
        cookie.Name = Name(environment, name);
        cookie.HttpOnly = true;
        cookie.SameSite = SameSiteMode.Lax;
        cookie.Path = "/";
        cookie.Domain = null;
        cookie.IsEssential = true;
        cookie.SecurePolicy = environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
    }
}
