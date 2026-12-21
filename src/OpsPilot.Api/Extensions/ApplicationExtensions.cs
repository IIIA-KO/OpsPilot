using OpsPilot.Api.Middleware;

namespace OpsPilot.Api.Extensions;

internal static class ApplicationExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureBasicServices()
        {
            builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
            builder.Services.AddApiProblemDetails();

            builder.AddDefaultHealthChecks();

            return builder;
        }

        public WebApplicationBuilder ConfigureLogging()
        {
            builder.Logging.ClearProviders();
            builder.Logging.AddJsonConsole();

            return builder;
        }
    }

    extension(WebApplication app)
    {
        public void ConfigureMiddleware()
        {
            app.UseSecurityHeaders();
            app.UseExceptionHandler();
            app.UseStatusCodePages();

            app.MapDefaultEndpoints();
        }
    }
}
