using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Api.Accounts;

internal static class AccountRequests
{
    public static string? Present(string? value, int maximumLength) =>
        !string.IsNullOrEmpty(value) && value.Length <= maximumLength ? value : null;

    public static ValidationError Missing(params (string? Value, Error Error)[] fields) =>
        new([.. fields.Where(x => x.Value is null).Select(x => x.Error)]);

    extension(HttpContext context)
    {
        public ClientInfo ClientInfo => new(context.Connection.RemoteIpAddress, context.Request.Headers.UserAgent);
    }
}
