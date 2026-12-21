using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace OpsPilot.Worker.Extensions;

internal static class HealthCheckExtensions
{
    private const string LiveTag = "live";

    extension(WebApplicationBuilder builder)
    {
        public void AddDefaultHealthChecks()
        {
            builder.Services.AddHealthChecks()
                .AddCheck("self", () => HealthCheckResult.Healthy(), [LiveTag]);
        }
    }

    extension(WebApplication app)
    {
        public void MapDefaultEndpoints()
        {
            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains(LiveTag),
                ResponseWriter = WriteStatusOnly,
            });
            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                ResponseWriter = WriteStatusOnly,
            });
        }
    }

    private static Task WriteStatusOnly(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        return context.Response.WriteAsync($$"""{"status":"{{report.Status}}"}""", context.RequestAborted);
    }
}
