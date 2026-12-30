using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpsPilot.DemoTelemetry;

internal sealed class LokiWriter
{
    private static readonly JsonSerializerOptions LineFormat = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _client;

    public LokiWriter(HttpClient client)
    {
        this._client = client;
    }

    public async Task WriteAsync(IReadOnlyCollection<LogLine> lines, CancellationToken cancellationToken)
    {
        var streams = lines
            .GroupBy(x => (x.Service, x.Level))
            .Select(group => new
            {
                stream = new { service = group.Key.Service, level = group.Key.Level, environment = "demo" },
                values = group.Select(x => new[]
                {
                    ((x.Time - DateTimeOffset.UnixEpoch).Ticks * TimeSpan.NanosecondsPerTick)
                        .ToString(CultureInfo.InvariantCulture),
                    Line(x),
                }),
            });

        using HttpResponseMessage response =
            await this._client.PostAsJsonAsync("/loki/api/v1/push", new { streams }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    internal static string Line(LogLine line) =>
        JsonSerializer.Serialize(
            new
            {
                line.Message,
                line.Operation,
                line.Route,
                line.Status,
                line.DurationMs,
                line.TraceId,
                line.SpanId,
                line.ErrorCode,
                line.Exception,
                line.SimilarSinceLast,
            },
            LineFormat
        );
}
