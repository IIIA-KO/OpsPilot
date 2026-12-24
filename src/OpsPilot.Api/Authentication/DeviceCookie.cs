using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Authentication;

internal static class DeviceCookie
{
    extension(HttpContext context)
    {
        public string? DeviceKey => context.Request.Cookies[context.DeviceCookieName];

        private string DeviceCookieName => CookieSecurity.Name(context.Environment, CookieSecurity.DeviceName);

        private IHostEnvironment Environment => context.RequestServices.GetRequiredService<IHostEnvironment>();

        public void RememberDevice(IssuedDevice device)
        {
            var cookie = new CookieBuilder();
            CookieSecurity.Apply(cookie, context.Environment, CookieSecurity.DeviceName);
            CookieOptions options = cookie.Build(context);
            options.Expires = device.ExpiresAt;
            context.Response.Cookies.Append(context.DeviceCookieName, device.Key, options);
        }
    }
}
