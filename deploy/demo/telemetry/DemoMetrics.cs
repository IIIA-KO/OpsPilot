using System.Globalization;
using System.Text;

namespace OpsPilot.DemoTelemetry;

internal sealed class DemoMetrics
{
    private static readonly double[] Bounds = [0.05, 0.1, 0.25, 0.5, 1, 2.5];

    private readonly Lock _gate = new();
    private readonly SortedDictionary<string, long> _requests = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, Durations> _durations = new(StringComparer.Ordinal);

    public void Record(DemoRequest request)
    {
        string labels = $"service=\"{request.Service}\",method=\"{request.Method}\",route=\"{request.Route}\"";
        lock (this._gate)
        {
            string counter = $"{labels},status=\"{request.Status}\"";
            this._requests[counter] = this._requests.GetValueOrDefault(counter) + 1;

            if (!this._durations.TryGetValue(labels, out Durations? durations))
            {
                this._durations[labels] = durations = new Durations(new long[Bounds.Length]);
            }

            durations.Add(request.Duration.TotalSeconds);
        }
    }

    public string Write()
    {
        var text = new StringBuilder("# TYPE http_requests_total counter\n");
        lock (this._gate)
        {
            foreach ((string labels, long count) in this._requests)
            {
                text.Append(CultureInfo.InvariantCulture, $"http_requests_total{{{labels}}} {count}\n");
            }

            text.Append("# TYPE http_request_duration_seconds histogram\n");
            foreach ((string labels, Durations durations) in this._durations)
            {
                for (int i = 0; i < Bounds.Length; i++)
                {
                    text.Append(
                        CultureInfo.InvariantCulture,
                        $"http_request_duration_seconds_bucket{{{labels},le=\"{Bounds[i]}\"}} {durations.Buckets[i]}\n"
                    );
                }

                text.Append(
                    CultureInfo.InvariantCulture,
                    $"""
                    http_request_duration_seconds_bucket{Braces(labels, ",le=\"+Inf\"")} {durations.Count}
                    http_request_duration_seconds_sum{Braces(labels)} {durations.Sum}
                    http_request_duration_seconds_count{Braces(labels)} {durations.Count}

                    """
                );
            }
        }

        return text.ToString();
    }

    private static string Braces(string labels, string more = "") => $"{{{labels}{more}}}";

    private sealed class Durations(long[] buckets)
    {
        public long[] Buckets { get; } = buckets;

        public long Count { get; private set; }

        public double Sum { get; private set; }

        public void Add(double seconds)
        {
            this.Count++;
            this.Sum += seconds;
            for (int i = 0; i < Bounds.Length; i++)
            {
                if (seconds <= Bounds[i])
                {
                    this.Buckets[i]++;
                }
            }
        }
    }
}
