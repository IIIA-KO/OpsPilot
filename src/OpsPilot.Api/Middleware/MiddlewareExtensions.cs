using OpsPilot.Api.ApiResults;
using OpsPilot.Domain;

namespace OpsPilot.Api.Middleware;

internal static class MiddlewareExtensions
{
    private static readonly Error HttpsRequired =
        Error.Problem("General.HttpsRequired", "This server accepts HTTPS requests only.");

    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; font-src 'self'; img-src 'self' data:; "
        + "connect-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";

    internal static void UseSecurityHeaders(this IApplicationBuilder app)
    {
        app.Use(static (context, next) =>
        {
            // Set as the response starts: an exception clears earlier headers, and the cookie code writes its own.
            context.Response.OnStarting(() =>
            {
                IHeaderDictionary headers = context.Response.Headers;
                headers.XContentTypeOptions = "nosniff";
                headers["Referrer-Policy"] = "no-referrer";
                // The API reference exists only in Development and brings inline scripts and styles.
                if (!context.Request.Path.StartsWithSegments("/scalar"))
                {
                    headers.ContentSecurityPolicy = ContentSecurityPolicy;
                }

                if (context.Request.Path.StartsWithSegments("/api"))
                {
                    headers.CacheControl = "no-store";
                }

                return Task.CompletedTask;
            });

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
