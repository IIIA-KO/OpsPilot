using OpsPilot.Application.Analysis;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Investigations;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.AI.Tests.Evaluation;

// A made-up incident. ExpectedSymptoms: the findings must name one word of every group.
internal sealed class Incident
{
    public static readonly DateTimeOffset Start = new(2026, 12, 20, 14, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset End = Start.AddMinutes(30);

    private static readonly Guid WorkspaceId = Guid.Parse("00000000-0000-7000-8000-000000000001");
    private static readonly Guid InvestigationId = Guid.Parse("00000000-0000-7000-8000-000000000002");
    private static readonly Guid Prometheus = Guid.Parse("00000000-0000-7000-8000-00000000000a");

    // One object for both paths, so that a line that is asked for again counts as the same evidence.
    public static readonly Integration Loki = (Integration)Integration.Create(
        WorkspaceId,
        "Loki",
        IntegrationProviderType.Loki,
        (HttpEndpoint)HttpEndpoint.Create("https://loki.example.com", IntegrationErrors.InvalidBaseUrl).Value!,
        (IntegrationSettings)IntegrationSettings.Create(null, null, 30, 120).Value!,
        Start).Value!;

    private readonly HashSet<EvidenceSignal> _failed = [];

    public Incident(string id, string title, params string[][] expectedSymptoms)
        : this(id, title, null, null, expectedSymptoms)
    {
    }

    public Incident(string id, string title, string? description, string? impact, string[][] expectedSymptoms)
    {
        this.Id = id;
        this.ExpectedSymptoms = expectedSymptoms;
        this.Details = new InvestigationDetails(
            InvestigationId, WorkspaceId, Guid.Empty, title, description, impact, InvestigationStatus.Analyzing, Start, End, null,
            [Prometheus, Loki.Id], End, End, null, null, false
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
        [.. Enum.GetValues<EvidenceSignal>().Where(x => x != EvidenceSignal.Logs).Select(this.Collection)];

    // The lines of Items, for a model that asks for the logs of the same service.
    public List<LogEntry> Errors { get; } = [];

    // Lines that the fixed collection does not see. The model gets them only when it asks.
    public List<LogEntry> Hidden { get; } = [];

    // The causes must name one word of every group.
    public IReadOnlyList<string[]> ExpectedCause { get; init; } = [];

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
        var labels = new Dictionary<string, string> { ["level"] = "error", ["service"] = service };
        this.Errors.Add(new LogEntry(time, message, labels));
        var content = new LogContent(time, "Error", service, message, false, labels, null);

        return this.Add(EvidenceType.Log, EvidenceSignal.ErrorLogs, $"error from {service}: {message}", EvidenceJson.Serialize(content), time);
    }

    public Incident Unseen(string service, double minute, string level, string message)
    {
        this.Hidden.Add(new LogEntry(
            At(minute), message, new Dictionary<string, string> { ["service"] = service, ["level"] = level }));

        return this;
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

    private static Guid Source(EvidenceSignal signal) => signal == EvidenceSignal.ErrorLogs ? Loki.Id : Prometheus;

    private static string Name(EvidenceSignal signal) => signal == EvidenceSignal.ErrorLogs ? "Loki" : "Prometheus";
}
