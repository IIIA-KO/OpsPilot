namespace OpsPilot.Api.Middleware;

internal static class MiddlewareExtensions
{
    internal static void UseSecurityHeaders(this IApplicationBuilder app)
    {
        app.Use(static (context, next) =>
        {
            context.Response.Headers.XContentTypeOptions = "nosniff";
            return next(context);
        });
    }
}
