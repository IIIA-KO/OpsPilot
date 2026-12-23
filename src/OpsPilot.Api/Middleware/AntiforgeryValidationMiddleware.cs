using Microsoft.AspNetCore.Antiforgery;
using OpsPilot.Api.ApiResults;
using OpsPilot.Domain;

namespace OpsPilot.Api.Middleware;

// UseAntiforgery alone does not reject JSON requests to minimal APIs.
internal sealed class AntiforgeryValidationMiddleware
{
    private static readonly Error InvalidToken =
        Error.Problem("General.InvalidAntiforgeryToken", "The antiforgery token is missing or not valid.");

    private readonly RequestDelegate _next;
    private readonly IAntiforgery _antiforgery;

    public AntiforgeryValidationMiddleware(RequestDelegate next, IAntiforgery antiforgery)
    {
        this._next = next;
        this._antiforgery = antiforgery;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        string method = context.Request.Method;
        bool safe = HttpMethods.IsGet(method)
            || HttpMethods.IsHead(method)
            || HttpMethods.IsOptions(method)
            || HttpMethods.IsTrace(method);
        // Anything but a route (no match, 405, 415) runs no handler and keeps its own status.
        if (!safe && context.GetEndpoint() is RouteEndpoint && context.Request.Path.StartsWithSegments("/api/v1"))
        {
            try
            {
                await this._antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                await ApiResult.Problem(InvalidToken).ExecuteAsync(context);

                return;
            }
        }

        await this._next(context);
    }
}
