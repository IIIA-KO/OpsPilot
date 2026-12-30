using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OpsPilot.DemoTelemetry;
using OpsPilot.Testing;

namespace OpsPilot.Demo.Tests;

internal sealed partial class Simulation
{
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(5);

    private readonly TrafficEngine _engine = new(20261225);
    private readonly TimeSpan _step;
    private readonly List<(DateTimeOffset Time, Dictionary<string, double> Samples)> _scrapes = [];

    public Simulation(IncidentOptions? options = null, TimeSpan? step = null)
    {
        this._step = step ?? TimeSpan.FromMilliseconds(500);
        this.Controller = new IncidentController(
            Options.Create(options ?? new IncidentOptions()),
            this.Time,
            NullLogger<IncidentController>.Instance
        );
        this.Advance();
    }

    public ControllableTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero));

    public IncidentController Controller { get; }

    public DemoMetrics Metrics { get; } = new();

    public RecentActivity Activity { get; } = new();

    public List<TrafficEvent> Events { get; } = [];

    public DateTimeOffset Now => this.Time.GetUtcNow();

    public IEnumerable<LogLine> Lines => this.Events.OfType<LogLine>();

    public IncidentRun Start(string incidentId)
    {
        Assert.Equal(StartResult.Started, this.Controller.Start(incidentId));

        return this.Controller.Current().Run!;
    }

    public void RunUntil(DateTimeOffset until)
    {
        while (this.Now < until)
        {
            this.Time.Advance(until - this.Now < this._step ? until - this.Now : this._step);
            this.Advance();
        }
    }

    public void RunFor(int seconds) => this.RunUntil(this.Now.AddSeconds(seconds));

    public double ServerErrorRate(string service, DateTimeOffset at) =>
        this.Increase(
            at,
            key => key.StartsWith("http_requests_total{", StringComparison.Ordinal)
                && key.Contains($"service=\"{service}\"", StringComparison.Ordinal)
                && key.Contains("status=\"5", StringComparison.Ordinal)
        ) / RateWindow.TotalSeconds;

    public double Percentile95(string service, DateTimeOffset at)
    {
        var buckets = new SortedDictionary<double, double>();
        (Dictionary<string, double> before, Dictionary<string, double> after) = this.Window(at);
        foreach ((string key, double value) in after)
        {
            if (key.StartsWith("http_request_duration_seconds_bucket{", StringComparison.Ordinal)
                && key.Contains($"service=\"{service}\"", StringComparison.Ordinal))
            {
                string bound = Bound().Match(key).Groups[1].Value;
                double le = bound == "+Inf" ? double.PositiveInfinity : double.Parse(bound, CultureInfo.InvariantCulture);
                buckets[le] = buckets.GetValueOrDefault(le) + value - before.GetValueOrDefault(key);
            }
        }

        double rank = buckets.GetValueOrDefault(double.PositiveInfinity) * 0.95;
        double lower = 0;
        double below = 0;
        foreach ((double le, double count) in buckets)
        {
            if (count >= rank && rank > 0)
            {
                return double.IsPositiveInfinity(le) ? lower : lower + ((le - lower) * (rank - below) / (count - below));
            }

            lower = le;
            below = count;
        }

        return 0;
    }

    public static Dictionary<string, double> Parse(string metrics) =>
        metrics.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !x.StartsWith('#'))
            .ToDictionary(
                x => x[..x.LastIndexOf(' ')],
                x => double.Parse(x[(x.LastIndexOf(' ') + 1)..], CultureInfo.InvariantCulture)
            );

    private double Increase(DateTimeOffset at, Func<string, bool> matches)
    {
        (Dictionary<string, double> before, Dictionary<string, double> after) = this.Window(at);

        return after.Where(x => matches(x.Key)).Sum(x => x.Value - before.GetValueOrDefault(x.Key));
    }

    private (Dictionary<string, double> Before, Dictionary<string, double> After) Window(DateTimeOffset at) =>
        (this.ScrapeAt(at - RateWindow), this.ScrapeAt(at));

    private Dictionary<string, double> ScrapeAt(DateTimeOffset at) =>
        this._scrapes.LastOrDefault(x => x.Time <= at).Samples ?? this._scrapes[0].Samples;

    private void Advance()
    {
        IReadOnlyList<TrafficEvent> events = this._engine.Advance(this.Now, this.Controller.Schedule());
        this.Events.AddRange(events);
        this.Metrics.Apply(events);
        this.Activity.Apply(events);
        if (this._scrapes.Count == 0 || this.Now - this._scrapes[^1].Time >= TimeSpan.FromSeconds(5))
        {
            this._scrapes.Add((this.Now, Parse(this.Metrics.Write())));
        }
    }

    [GeneratedRegex("le=\"([^\"]+)\"")]
    private static partial Regex Bound();
}
