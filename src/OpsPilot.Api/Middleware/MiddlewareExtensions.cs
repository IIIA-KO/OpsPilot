using OpsPilot.Api.ApiResults;
using OpsPilot.Domain;

namespace OpsPilot.Api.Middleware;

internal static class MiddlewareExtensions
{
    private static readonly Error HttpsRequired =
        Error.Problem("General.HttpsRequired", "This server accepts HTTPS requests only.");

    internal static void UseSecurityHeaders(this IApplicationBuilder app)
    {
        app.Use(static (context, next) =>
        {
            context.Response.Headers.XContentTypeOptions = "nosniff";
            if (context.Request.Path.StartsWithSegments("/api/v1/auth"))
            {
                // Set as the response starts, after the cookie and antiforgery code have written their own.
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers.CacheControl = "no-store";

                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
    }

    internal static void UseRequireHttps(this IApplicationBuilder app)
    {
        app.Use(static (context, next) =>
            context.Request.IsHttps || context.Request.Path.StartsWithSegments("/health")
                ? next(context)
                : ApiResult.Problem(HttpsRequired).ExecuteAsync(context));
    }
}
