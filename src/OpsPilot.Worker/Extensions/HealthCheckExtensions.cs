using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpsPilot.Hosting.Health;
using OpsPilot.Infrastructure;
using OpsPilot.Worker.Jobs;

namespace OpsPilot.Worker.Extensions;

internal static class HealthCheckExtensions
{
    private const string LiveTag = "live";

    extension(WebApplicationBuilder builder)
    {
        public void AddDefaultHealthChecks()
        {
            builder.Services.AddHealthChecks()
                .AddCheck("self", () => HealthCheckResult.Healthy(), [LiveTag])
                .AddCheck<JobLoopHealthCheck>("job-loop", tags: [LiveTag])
                .AddDatabaseCheck();
        }
    }

    extension(WebApplication app)
    {
        public void MapDefaultEndpoints()
        {
            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = registration => registration.Tags.Contains(LiveTag),
                ResponseWriter = HealthResponse.WriteAsync,
            });
            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                ResponseWriter = HealthResponse.WriteAsync,
            });
        }
    }
}
