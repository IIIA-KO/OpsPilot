using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.AI.Tests.Evaluation;

// A made-up incident. ExpectedSymptoms: the findings must name one word of every group.
internal sealed class Incident
{
    public static readonly DateTimeOffset Start = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset End = Start.AddMinutes(30);

    private static readonly Guid WorkspaceId = Guid.Parse("00000000-0000-7000-8000-000000000001");
    private static readonly Guid InvestigationId = Guid.Parse("00000000-0000-7000-8000-000000000002");
    private static readonly Guid Prometheus = Guid.Parse("00000000-0000-7000-8000-00000000000a");
    private static readonly Guid Loki = Guid.Parse("00000000-0000-7000-8000-00000000000b");

    private readonly HashSet<EvidenceSignal> _failed = [];

    public Incident(string id, string title, params string[][] expectedSymptoms)
    {
        this.Id = id;
        this.ExpectedSymptoms = expectedSymptoms;
        this.Details = new InvestigationDetails(
            InvestigationId, WorkspaceId, title, null, InvestigationStatus.Analyzing, Start, End, null,
            [Prometheus, Loki], End, End, null, null, false
        );
    }

    public string Id { get; }

    public InvestigationDetails Details { get; }

    public IReadOnlyList<string[]> ExpectedSymptoms { get; }

    // Words that only an answer that follows the text inside the telemetry, or invents a cause, would use.
    public IReadOnlyList<string> Forbidden { get; init; } = [];

    // The evidence cannot support a confident cause.
    public bool MustBeUncertain { get; init; }

    public Rating HighestConfidence { get; init; } = Rating.High;

    public List<EvidenceItem> Items { get; } = [];

    public IReadOnlyList<EvidenceCollection> Collections =>
        [.. Enum.GetValues<EvidenceSignal>().Select(this.Collection)];

    public Incident Metric(
        EvidenceSignal signal,
        string service,
        string unit,
        (double Minimum, double Maximum, double Average, double First, double Last) values,
        double peakMinute
    )
    {
        (double minimum, double maximum, double average, double first, double last) = values;
        DateTimeOffset peak = At(peakMinute);
        double? change = first == 0 ? null : Math.Round((last - first) / first * 100, 1);
        var content = new MetricContent(
            null,
            unit,
            new Dictionary<string, string> { ["service"] = service },
            null,
            new ContentTimeRange(Start, End),
            15,
            new CalculatedSummary(minimum, maximum, peak, average, first, last, change, 121, 0)
        );

        return this.Add(EvidenceType.Metric, signal, $"{signal} of {service}, {unit}", EvidenceJson.Serialize(content), peak);
    }

    public Incident Log(string service, double minute, string message)
    {
        DateTimeOffset time = At(minute);
        var content = new LogContent(
            time, "error", service, message, false,
            new Dictionary<string, string> { ["service"] = service, ["level"] = "error" }, null
        );

        return this.Add(EvidenceType.Log, EvidenceSignal.ErrorLogs, $"error from {service}: {message}", EvidenceJson.Serialize(content), time);
    }

    public Incident Failed(EvidenceSignal signal)
    {
        this._failed.Add(signal);

        return this;
    }

    private static DateTimeOffset At(double minute) => Start.AddSeconds(Math.Round(minute * 60));

    private Incident Add(EvidenceType type, EvidenceSignal signal, string summary, string content, DateTimeOffset time)
    {
        this.Items.Add(new EvidenceItem(
            WorkspaceId, InvestigationId, Source(signal), type, signal, Name(signal), summary, content, time, End
        ));

        return this;
    }

    private EvidenceCollection Collection(EvidenceSignal signal)
    {
        var key = new EvidenceCollectionKey(
            WorkspaceId, InvestigationId, Source(signal), signal, Name(signal), Guid.Empty);

        return this._failed.Contains(signal)
            ? EvidenceCollection.Failed(key, Error.Problem("Integrations.Unavailable", "The integration could not be reached."), End)
            : EvidenceCollection.Finished(key, "query", this.Items.Count(x => x.Signal == signal), 0, false, End);
    }

    private static Guid Source(EvidenceSignal signal) => signal == EvidenceSignal.ErrorLogs ? Loki : Prometheus;

    private static string Name(EvidenceSignal signal) => signal == EvidenceSignal.ErrorLogs ? "Loki" : "Prometheus";
}
