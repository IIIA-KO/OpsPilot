namespace OpsPilot.DemoTelemetry;

internal sealed record ServiceActivity(string Name, int RequestsPerMinute, double ErrorPercent, int P95Milliseconds);

internal sealed record ErrorLogEntry(DateTimeOffset Time, string Service, string Message);

internal sealed class RecentActivity
{
    private const int ErrorLogCount = 8;

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private readonly Lock _gate = new();
    private readonly Queue<RequestEnded> _requests = new();
    private readonly Queue<ErrorLogEntry> _errors = new();

    public void Apply(IEnumerable<TrafficEvent> events)
    {
        lock (this._gate)
        {
            foreach (TrafficEvent item in events)
            {
                if (item is RequestEnded request)
                {
                    this._requests.Enqueue(request);
                    this.Trim(request.Time);
                }
                else if (item is LogLine { Level: "error" } line)
                {
                    this._errors.Enqueue(new ErrorLogEntry(line.Time, line.Service, line.Message));
                    if (this._errors.Count > ErrorLogCount)
                    {
                        this._errors.Dequeue();
                    }
                }
            }
        }
    }

    public (ServiceActivity[] Services, ErrorLogEntry[] ErrorLogs) Read(DateTimeOffset now)
    {
        lock (this._gate)
        {
            this.Trim(now);
            ILookup<string, RequestEnded> byService = this._requests.ToLookup(x => x.Endpoint.Service);

            return (
                [.. Catalogue.Services.Select(name => Summarize(name, [.. byService[name]]))],
                [.. this._errors.Reverse()]
            );
        }
    }

    private void Trim(DateTimeOffset now)
    {
        while (this._requests.TryPeek(out RequestEnded? oldest) && now - oldest.Time > Window)
        {
            this._requests.Dequeue();
        }
    }

    private static ServiceActivity Summarize(string name, RequestEnded[] requests)
    {
        if (requests.Length == 0)
        {
            return new ServiceActivity(name, 0, 0, 0);
        }

        TimeSpan[] durations = [.. requests.Select(x => x.Duration).Order()];
        TimeSpan p95 = durations[(int)Math.Ceiling(durations.Length * 0.95) - 1];
        double errors = requests.Count(x => x.Status >= 500) * 100.0 / requests.Length;

        return new ServiceActivity(name, requests.Length, Math.Round(errors, 1), (int)Math.Round(p95.TotalMilliseconds));
    }
}
