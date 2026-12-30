using System.Globalization;
using System.Text;

namespace OpsPilot.DemoTelemetry;

internal sealed class DemoMetrics
{
    private static readonly double[] Bounds = [0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 7.5, 10, 15, 30];
    private static readonly int[] Statuses = [200, 201, 404, 499, 500, 502, 503, 504];

    private readonly Lock _gate = new();
    private readonly Family _requests = new("http_requests_total", "counter");
    private readonly Family _inProgress = new("http_requests_in_progress", "gauge");
    private readonly Family _dependencyErrors = new("dependency_errors_total", "counter");
    private readonly Family _jobs = new("background_jobs_total", "counter");
    private readonly Family _pending = new("background_jobs_pending", "gauge");
    private readonly Family _ordersCreated = new("orders_created_total", "counter");
    private readonly Family _ordersFailed = new("orders_failed_total", "counter");
    private readonly Family _cpu = new("process_cpu_seconds_total", "counter");
    private readonly Family _memory = new("process_working_set_bytes", "gauge");
    private readonly Histogram _requestDurations = new("http_request_duration_seconds");
    private readonly Histogram _dependencyDurations = new("dependency_duration_seconds");
    private readonly Histogram _jobDurations = new("background_job_duration_seconds");

    // Every series exists from the start, because a rate misses the first increase of a series that appears later.
    public DemoMetrics()
    {
        foreach (Endpoint endpoint in Catalogue.Endpoints)
        {
            this._requestDurations.Register(Labels(endpoint));
            foreach (int status in Statuses)
            {
                this._requests.Add(Labels(endpoint, status), 0);
            }
        }

        foreach ((string service, string dependency) in Catalogue.Dependencies)
        {
            this._dependencyDurations.Register(Labels(service, dependency));
            this._dependencyErrors.Add(Labels(service, dependency), 0);
        }

        foreach (string service in Catalogue.Services)
        {
            this._inProgress.Add(Service(service), 0);
            this._cpu.Add(Service(service), 0);
            this._memory.Set(Service(service), 0);
        }

        this._jobDurations.Register(Service(Catalogue.Processor));
        this._jobs.Add(Service(Catalogue.Processor), 0);
        this._pending.Set(Service(Catalogue.Processor), 0);
        this._ordersCreated.Add(Service(Catalogue.Orders), 0);
        this._ordersFailed.Add(Service(Catalogue.Orders), 0);
    }

    public void Apply(IEnumerable<TrafficEvent> events)
    {
        lock (this._gate)
        {
            foreach (TrafficEvent item in events)
            {
                this.Apply(item);
            }
        }
    }

    public string Write()
    {
        var text = new StringBuilder();
        lock (this._gate)
        {
            foreach (Family family in (Family[])
                [this._requests, this._inProgress, this._dependencyErrors, this._jobs, this._pending,
                    this._ordersCreated, this._ordersFailed, this._cpu, this._memory])
            {
                family.Write(text);
            }

            this._requestDurations.Write(text);
            this._dependencyDurations.Write(text);
            this._jobDurations.Write(text);
        }

        return text.ToString();
    }

    private void Apply(TrafficEvent item)
    {
        switch (item)
        {
            case RequestStarted started:
                this._inProgress.Add(Service(started.Service), 1);
                break;
            case RequestEnded ended:
                this._inProgress.Add(Service(ended.Endpoint.Service), -1);
                this._requests.Add(Labels(ended.Endpoint, ended.Status), 1);
                this._requestDurations.Observe(Labels(ended.Endpoint), ended.Duration.TotalSeconds);
                break;
            case DependencyCalled call:
                this._dependencyDurations.Observe(Labels(call.Service, call.Dependency), call.Duration.TotalSeconds);
                this._dependencyErrors.Add(Labels(call.Service, call.Dependency), call.Failed ? 1 : 0);
                break;
            case JobEnded job:
                this._jobs.Add(Service(Catalogue.Processor), 1);
                this._jobDurations.Observe(Service(Catalogue.Processor), job.Duration.TotalSeconds);
                break;
            case PendingJobs pending:
                this._pending.Set(Service(Catalogue.Processor), pending.Count);
                break;
            case OrderFinished order:
                (order.Created ? this._ordersCreated : this._ordersFailed).Add(Service(Catalogue.Orders), 1);
                break;
            case ResourcesSampled sample:
                this._cpu.Add(Service(sample.Service), sample.CpuSeconds);
                this._memory.Set(Service(sample.Service), sample.MemoryBytes);
                break;
        }
    }

    private static string Service(string service) => $"service=\"{service}\"";

    private static string Labels(string service, string dependency) =>
        $"{Service(service)},dependency=\"{dependency}\"";

    private static string Labels(Endpoint endpoint) =>
        $"{Service(endpoint.Service)},method=\"{endpoint.Method}\",route=\"{endpoint.Route}\"";

    private static string Labels(Endpoint endpoint, int status) =>
        string.Create(CultureInfo.InvariantCulture, $"{Labels(endpoint)},status=\"{status}\"");

    private sealed class Family(string name, string type)
    {
        private readonly SortedDictionary<string, double> _series = new(StringComparer.Ordinal);

        public void Add(string labels, double value) =>
            this._series[labels] = this._series.GetValueOrDefault(labels) + value;

        public void Set(string labels, double value) => this._series[labels] = value;

        public void Write(StringBuilder text)
        {
            text.Append(CultureInfo.InvariantCulture, $"# TYPE {name} {type}\n");
            foreach ((string labels, double value) in this._series)
            {
                text.Append(CultureInfo.InvariantCulture, $"{name}{{{labels}}} {value}\n");
            }
        }
    }

    private sealed class Histogram(string name)
    {
        private readonly SortedDictionary<string, Durations> _series = new(StringComparer.Ordinal);

        public void Register(string labels) => this._series[labels] = new Durations();

        public void Observe(string labels, double seconds) => this._series[labels].Add(seconds);

        public void Write(StringBuilder text)
        {
            text.Append(CultureInfo.InvariantCulture, $"# TYPE {name} histogram\n");
            foreach ((string labels, Durations durations) in this._series)
            {
                for (int i = 0; i < Bounds.Length; i++)
                {
                    text.Append(
                        CultureInfo.InvariantCulture,
                        $"{name}_bucket{{{labels},le=\"{Bounds[i]}\"}} {durations.Buckets[i]}\n"
                    );
                }

                text.Append(CultureInfo.InvariantCulture, $"{name}_bucket{{{labels},le=\"+Inf\"}} {durations.Count}\n");
                text.Append(CultureInfo.InvariantCulture, $"{name}_sum{{{labels}}} {durations.Sum}\n");
                text.Append(CultureInfo.InvariantCulture, $"{name}_count{{{labels}}} {durations.Count}\n");
            }
        }
    }

    private sealed class Durations
    {
        public long[] Buckets { get; } = new long[Bounds.Length];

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
