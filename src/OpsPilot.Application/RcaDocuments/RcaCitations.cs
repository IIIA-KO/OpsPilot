using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.RcaDocuments;

internal enum RcaDetail
{
    Quotes = 0,
    ShortQuotes = 1,
    WithoutQuotes = 2,
}

// Numbers the evidence and writes it into the document, so that it can be read without OpsPilot and after the evidence is deleted.
// The names in brackets are links on the site, and the export removes them.
internal sealed partial class RcaCitations
{
    private const int QuoteMaxLength = 200;
    private const int ShortQuoteMaxLength = 80;
    private const int NameMaxLength = 100;
    private const int SourcesPerStatement = 3;
    private const int NamesPerSource = 5;

    private static readonly string[] MessageProperties = ["message", "msg", "@m", "error"];

    private readonly IReadOnlyDictionary<string, Guid> _ids;
    private readonly Dictionary<Guid, string> _names;
    private readonly Dictionary<Guid, Source> _sources;
    private readonly Dictionary<string, Source[]> _alike;
    private readonly SensitiveDataRedactor _redactor;
    private readonly List<Source> _numbered = [];
    private readonly HashSet<string> _shown = [];

    public RcaCitations(IReadOnlyDictionary<string, Guid> ids, IReadOnlyList<EvidenceItem> items, SensitiveDataRedactor redactor)
    {
        this._redactor = redactor;
        this._ids = ids;
        this._names = ids.GroupBy(x => x.Value).ToDictionary(x => x.Key, x => x.First().Key);
        this._sources = items.ToDictionary(x => x.Id, this.Describe);
        // The AI can ask for a line that is already stored, and that line happened only once.
        this._alike = items
            .DistinctBy(x => (x.SourceIntegrationId, x.ContentHash))
            .Select(x => this._sources[x.Id])
            .GroupBy(x => x.Key)
            .ToDictionary(x => x.Key, x => x.OrderBy(y => y.Time).ToArray());
    }

    public RcaDetail Detail { get; set; }

    // A source gets its number at the first mention and keeps it in the whole document.
    public string Of(IReadOnlyList<Guid> ids)
    {
        if (ids.Count == 0)
        {
            return string.Empty;
        }

        string[] names = [.. this.SourcesOf(ids).Select(this.Number)];

        return names.Length == 0 ? "evidence no longer stored" : string.Join(", ", names);
    }

    public string InBrackets(IReadOnlyList<Guid> ids) => ids.Count == 0 ? string.Empty : $" ({this.Of(ids)})";

    // Metrics describe a whole period, so only a log line says when something happened. The AI can cite a late copy of a line,
    // which would date a cause after its effect, so the first copy counts.
    public DateTimeOffset? TimeOf(IReadOnlyList<Guid> ids) =>
        ids.Select(x => this._sources.GetValueOrDefault(x)).OfType<Source>().Where(x => x.IsLog)
            .Min(x => (DateTimeOffset?)(this._alike.TryGetValue(x.Key, out Source[]? alike) ? alike[0].Time : x.Time));

    // Every source is shown once. After that, its number is enough.
    public void ShowAgain() => this._shown.Clear();

    public string? Blocks(IReadOnlyList<Guid> ids)
    {
        if (ids.Count == 0)
        {
            return null;
        }

        Source[] sources = this.SourcesOf(ids);
        if (sources.Length == 0)
        {
            return "The evidence for this is no longer stored.";
        }

        string[] seen = [.. sources.Where(x => this._shown.Contains(x.Key)).Select(this.Number)];
        string[] blocks = [.. sources.Where(x => this._shown.Add(x.Key)).Select(this.Block)];

        return string.Join("\n\n", seen.Length == 0
            ? blocks
            : blocks.Append($"See {(blocks.Length == 0 ? string.Empty : "also ")}{string.Join(", ", seen)}."));
    }

    public string RemainingBlocks() =>
        string.Join("\n\n", this._numbered.Where(x => this._shown.Add(x.Key)).Select(this.Block).ToArray());

    // Models also write names into their sentences, which mean nothing to a reader of the document.
    public string Expand(string text) => NameInText.Replace(text, match =>
    {
        Guid[] ids = [.. Name.Matches(match.Value).Select(x => this._ids.GetValueOrDefault(x.Value)).Where(x => x != Guid.Empty)];
        if (ids.Length == 0)
        {
            return match.Value;
        }

        return match.Value[0] == '(' ? $"({this.Of(ids)})" : this.Of(ids);
    });

    private Source[] SourcesOf(IReadOnlyList<Guid> ids) =>
    [
        .. ids.Select(x => this._sources.GetValueOrDefault(x))
            .OfType<Source>()
            .DistinctBy(x => x.Key)
            .Take(SourcesPerStatement),
    ];

    private string Number(Source source)
    {
        int index = this._numbered.FindIndex(x => x.Key == source.Key);
        if (index < 0)
        {
            index = this._numbered.Count;
            this._numbered.Add(source);
        }

        return string.Create(CultureInfo.InvariantCulture, $"Evidence {index + 1}");
    }

    private string Block(Source source)
    {
        Source[] alike = this._alike.GetValueOrDefault(source.Key) ?? [source];
        string[] names = [.. alike.Select(x => this._names.GetValueOrDefault(x.Id)).OfType<string>()];
        string more = names.Length > NamesPerSource ? string.Create(CultureInfo.InvariantCulture, $" and {names.Length - NamesPerSource} more") : string.Empty;
        string links = names.Length == 0 ? string.Empty : $" [{string.Join(", ", names.Take(NamesPerSource))}{more}]";
        string lines = alike.Length == 1 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", {alike.Length} collected lines");
        string time = source.Period is { } period
            ? Range(period.From, period.To)
            : Range(alike[0].Time, alike[^1].Time) + lines;
        string? content = (this.Detail, source.IsLog) switch
        {
            (RcaDetail.WithoutQuotes, _) => null,
            (RcaDetail.ShortQuotes, true) => $"\n> Message: \"{Short(source.Text, ShortQuoteMaxLength)}\"",
            (_, true) => $"\n> Message: \"{source.Text}\"",
            _ => $"\n> Values: {source.Text}",
        };

        return $"> {this.Number(source)}: {source.Name}{links}\n> Source: {source.Provider}\n> Time: {time}{content}";
    }

    private static string Range(DateTimeOffset from, DateTimeOffset to) =>
        Clock(from) == Clock(to) ? $"{Clock(from)} UTC" : $"{Clock(from)} to {Clock(to)} UTC";

    private static string Clock(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private Source Describe(EvidenceItem item)
    {
        string provider = Short(item.Source, NameMaxLength);
        DateTimeOffset time = item.EventTimestamp ?? item.CollectedAt;
        try
        {
            if (item.Type == EvidenceType.Log
                && JsonSerializer.Deserialize<LogContent>(item.Content, EvidenceJson.Options) is { Message: not null } log)
            {
                string service = Short(log.Service ?? "unknown service", NameMaxLength);
                string name = log.Severity is { } severity ? $"{service} {severity.ToLowerInvariant()} log" : $"{service} log";
                string message = StorableText.Cut(Message(log.Message), int.MaxValue);

                return new Source(
                    item.Id,
                    $"{item.SourceIntegrationId}\n{name}\n{message}",
                    name,
                    // Reading the message out of its JSON removes the escapes, so it is a new text for the redactor.
                    new Lazy<string>(() => Short(this._redactor.RedactOrMask(message), QuoteMaxLength)),
                    provider,
                    time,
                    true
                );
            }

            if (item.Type == EvidenceType.Metric
                && JsonSerializer.Deserialize<MetricContent>(item.Content, EvidenceJson.Options) is { CalculatedSummary: not null, Unit: not null } metric)
            {
                (string low, string high) = (
                    Measure(metric.CalculatedSummary.Minimum, metric.Unit),
                    Measure(metric.CalculatedSummary.Maximum, metric.Unit)
                );

                return new Source(
                    item.Id,
                    item.Id.ToString(),
                    $"{Short(ServiceOf(item, metric.Unit) ?? item.Source, NameMaxLength)} {SignalName(item.Signal)}",
                    new Lazy<string>(low == high
                        ? $"steady at {high}"
                        : $"{low} to {high}, highest at {Clock(metric.CalculatedSummary.MaximumAt)} UTC"),
                    provider,
                    metric.CalculatedSummary.MaximumAt,
                    false
                )
                {
                    Period = metric.TimeRange,
                };
            }
        }
        catch (JsonException)
        {
            // Falls back to the summary, which every item can have.
        }

        string summary = Short(item.Summary ?? "no text", QuoteMaxLength);

        return new Source(item.Id, $"{item.Source}\n{summary}", provider, new Lazy<string>(summary), provider, time, true);
    }

    // Which label holds the service is a setting, and the summary was written with it.
    private static string? ServiceOf(EvidenceItem item, string unit)
    {
        string start = $"{item.Signal} of ";
        int end = item.Summary?.IndexOf($", {unit}: ", StringComparison.Ordinal) ?? -1;

        return end > start.Length && item.Summary!.StartsWith(start, StringComparison.Ordinal) ? item.Summary[start.Length..end] : null;
    }

    private static string SignalName(EvidenceSignal? signal) => signal switch
    {
        EvidenceSignal.RequestRate => "request rate",
        EvidenceSignal.ErrorRate => "error rate",
        EvidenceSignal.Latency => "latency",
        _ => "metric",
    };

    private static string Measure(double value, string unit)
    {
        (double number, string name) = unit switch
        {
            _ when unit.StartsWith("seconds", StringComparison.Ordinal) && value < 1 => (value * 1000, " ms"),
            _ when unit.StartsWith("seconds", StringComparison.Ordinal) => (value, " s"),
            _ when unit.EndsWith("/second", StringComparison.Ordinal) => (value, " per second"),
            _ => (value, $" {unit}"),
        };

        return decimal.TryParse(number.ToString("G3", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal rounded)
            ? rounded.ToString(CultureInfo.InvariantCulture) + name
            : number.ToString("G3", CultureInfo.InvariantCulture) + name;
    }

    private static string Message(string line)
    {
        if (!line.AsSpan().TrimStart().StartsWith("{"))
        {
            return line;
        }

        try
        {
            using var json = JsonDocument.Parse(line);

            return MessageProperties
                .Select(x => json.RootElement.TryGetProperty(x, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null)
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? line;
        }
        // Half of a surrogate pair is an InvalidOperationException.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return line;
        }
    }

    private static string Short(string text, int length)
    {
        string line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace('"', '\'');

        return line.Length <= length ? line : StorableText.Cut(line, length).TrimEnd() + "…";
    }

    [GeneratedRegex(@"\(E\d{1,4}(?:(?:, | and |, and )E\d{1,4})*\)|\b(?:evidence |items? )?E\d{1,4}\b", RegexOptions.CultureInvariant)]
    private static partial Regex NameInText { get; }

    [GeneratedRegex(@"E\d{1,4}", RegexOptions.CultureInvariant)]
    private static partial Regex Name { get; }

    private sealed record Source(Guid Id, string Key, string Name, Lazy<string> Quote, string Provider, DateTimeOffset Time, bool IsLog)
    {
        public ContentTimeRange? Period { get; init; }

        public string Text => this.Quote.Value;
    }
}
