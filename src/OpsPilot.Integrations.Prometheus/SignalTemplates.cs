using System.Globalization;
using OpsPilot.Domain.Evidence;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Prometheus;

internal sealed record SignalTemplate(string Query, string Unit);

internal static class SignalTemplates
{
    private const string CommonRequests = "http_requests_total";
    private const string CommonDuration = "http_request_duration_seconds";
    private const string OpenTelemetryDuration = "http_server_request_duration_seconds";

    private static readonly TimeSpan MinimumWindow = TimeSpan.FromMinutes(5);

    private static readonly string[] RequestCounters =
        [CommonRequests, $"{CommonDuration}_count", $"{OpenTelemetryDuration}_count"];

    private static readonly (string Counter, string StatusLabel)[] StatusCounters =
    [
        (CommonRequests, "status"),
        (CommonRequests, "code"),
        (CommonRequests, "status_code"),
        ($"{OpenTelemetryDuration}_count", "http_response_status_code"),
    ];

    private static readonly string[] Histograms = [CommonDuration, OpenTelemetryDuration];

    public static SignalTemplate? For(SignalQuery query, TimeSpan step)
    {
        string label = query.ServiceLabel;
        string window = $"[{Seconds(step > MinimumWindow ? step : MinimumWindow)}s]";
        string service = query.ServiceName is { } name ? $"{label}=\"{Escape(name)}\"" : string.Empty;

        string Rate(string metric, string matcher = "") =>
            $"rate({metric}{{{string.Join(',', new[] { service, matcher }.Where(x => x.Length > 0))}}}{window})";

        return query.Signal switch
        {
            EvidenceSignal.RequestRate => new SignalTemplate(
                FirstPerService(label, RequestCounters.Select(x => (x, $"sum by ({label}) ({Rate(x)})"))),
                "requests/second"
            ),
            // Without the zero branch a service with no failures would look like a service with no metrics.
            EvidenceSignal.ErrorRate => new SignalTemplate(
                FirstPerService(label, StatusCounters.Select(x => (
                    x.Counter,
                    $"(sum by ({label}) ({Rate(x.Counter, $"{x.StatusLabel}=~\"5..\"")}) or 0 * sum by ({label}) ({Rate(x.Counter, $"{x.StatusLabel}!=\"\"")}))"
                ))),
                "5xx responses/second"
            ),
            EvidenceSignal.Latency => new SignalTemplate(
                FirstPerService(label, Histograms.Select(x => (
                    x,
                    $"histogram_quantile(0.95, sum by ({label}, le) ({Rate($"{x}_bucket")}))"
                ))),
                "seconds (95th percentile)"
            ),
            _ => null,
        };
    }

    // A service can report the same thing under two names, so only the first name that it uses counts.
    private static string FirstPerService(string label, IEnumerable<(string Metric, string Expression)> candidates) =>
        string.Join(
            $" or on ({label}) ",
            candidates.Select(x => $"label_replace({x.Expression}, \"__name__\", \"{x.Metric}\", \"\", \"\")")
        );

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string Seconds(TimeSpan value) =>
        Math.Ceiling(value.TotalSeconds).ToString("0", CultureInfo.InvariantCulture);
}
