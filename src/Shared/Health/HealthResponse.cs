using HealthChecks.UI.Client;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace OpsPilot.Hosting.Health;

internal static class HealthResponse
{
    public static Task WriteAsync(HttpContext context, HealthReport report)
    {
        // The library's NoExceptionDetails writer still returns the exception message as the description.
        var entries = report.Entries.ToDictionary(
            entry => entry.Key,
            entry => new HealthReportEntry(entry.Value.Status, null, entry.Value.Duration, null, null, entry.Value.Tags)
        );

        return UIResponseWriter.WriteHealthCheckUIResponse(
            context,
            new HealthReport(entries, report.Status, report.TotalDuration)
        );
    }
}
