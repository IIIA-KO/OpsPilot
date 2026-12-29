using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace OpsPilot.Api.Middleware;

internal static class WebAppExtensions
{
    private const string EntryPage = "index.html";

    private static readonly PathString Assets = "/assets";
    private static readonly PathString[] ServerPaths = ["/api", "/health", "/openapi", "/scalar"];

    extension(WebApplication app)
    {
        public void UseWebApp()
        {
            // Only the container image holds the built site. During development Vite serves it.
            IFileInfo page = app.Environment.WebRootFileProvider.GetFileInfo(EntryPage);
            if (!page.Exists)
            {
                return;
            }

            app.UseWhen(
                context => context.Request.Path.StartsWithSegments(Assets),
                assets => assets.UseResponseCompression()
            );
            app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = SetCaching });

            // The browser asks for the address of a page, such as /login, when it is reloaded.
            app.Use((context, next) => IsPage(context) ? SendAsync(context, page) : next(context));
        }
    }

    private static bool IsPage(HttpContext context) =>
        (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
        && context.GetEndpoint() is null
        && !Path.HasExtension(context.Request.Path.Value)
        && !ServerPaths.Any(x => context.Request.Path.StartsWithSegments(x));

    private static async Task SendAsync(HttpContext context, IFileInfo page)
    {
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.ContentLength = page.Length;
        context.Response.Headers.CacheControl = "no-cache";
        if (HttpMethods.IsGet(context.Request.Method))
        {
            await context.Response.SendFileAsync(page, context.RequestAborted);
        }
    }

    // The build puts a hash of the content in the names under /assets.
    private static void SetCaching(StaticFileResponseContext context) =>
        context.Context.Response.Headers.CacheControl = context.Context.Request.Path.StartsWithSegments(Assets)
            ? "public, max-age=31536000, immutable"
            : "no-cache";
}
