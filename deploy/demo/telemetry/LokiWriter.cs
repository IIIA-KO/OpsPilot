using System.Globalization;
using System.Text.Json;

namespace OpsPilot.DemoTelemetry;

internal sealed class LokiWriter
{
    private readonly HttpClient _client;

    public LokiWriter(HttpClient client)
    {
        this._client = client;
    }

    public async Task WriteAsync(IReadOnlyCollection<DemoRequest> requests, CancellationToken cancellationToken)
    {
        var streams = requests
            .GroupBy(x => (x.Service, Level: x.Status >= 500 ? "error" : "info"))
            .Select(group => new
            {
                stream = new { service = group.Key.Service, level = group.Key.Level, environment = "demo" },
                values = group.Select(x => new[]
                {
                    (x.Time.ToUnixTimeMilliseconds() * 1_000_000).ToString(CultureInfo.InvariantCulture),
                    Line(x),
                }),
            });

        using HttpResponseMessage response =
            await this._client.PostAsJsonAsync("/loki/api/v1/push", new { streams }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private static string Line(DemoRequest request) =>
        JsonSerializer.Serialize(new
        {
            message = request.Status >= 500 ? "Request failed: upstream dependency timed out" : "Request completed",
            method = request.Method,
            route = request.Route,
            status = request.Status,
            durationMs = Math.Round(request.Duration.TotalMilliseconds),
            traceId = request.TraceId,
        });
}
