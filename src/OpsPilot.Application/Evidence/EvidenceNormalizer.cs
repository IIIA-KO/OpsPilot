using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Evidence;

internal sealed record NormalizedEvidence(IReadOnlyList<EvidenceItem> Items, int WithheldCount, bool IsTruncated);

internal sealed record EvidenceShare(int Items, int Bytes);

internal sealed class EvidenceNormalizer
{
    private const int MaximumLabels = 50;
    private const int LabelMaxLength = 1000;
    private const int LabelMaxInputLength = 10_000;
    private const int SummaryMessageLength = 200;

    private static readonly TimeSpan TimestampTolerance = TimeSpan.FromSeconds(1);

    private static readonly string[] SeverityLabels = ["level", "detected_level", "severity", "severity_text"];

    private readonly SensitiveDataRedactor _redactor;
    private readonly int _maximumItemBytes;
    private readonly TimeSpan _maximumTime;
    private readonly TimeProvider _timeProvider;

    public EvidenceNormalizer(SensitiveDataRedactor redactor, EvidenceOptions options, TimeProvider timeProvider)
    {
        this._redactor = redactor;
        this._maximumItemBytes = options.MaximumSingleEvidenceItemBytes;
        this._maximumTime = TimeSpan.FromSeconds(options.MaximumRedactionSecondsPerQuery);
        this._timeProvider = timeProvider;
    }

    public NormalizedEvidence Metrics(
        EvidenceCollectionKey key,
        SignalQuery query,
        MetricSignalResult result,
        EvidenceShare share,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        (MetricSeries Series, CalculatedSummary Summary)[] ranked =
        [
            .. result.Series
                .Select(x => (Series: x, Summary: Summarize(x.Samples, query.TimeRange)!))
                .Where(x => x.Summary is not null)
                .OrderByDescending(x => x.Summary.Maximum)
                .ThenBy(x => LabelKey(x.Series.Labels), StringComparer.Ordinal),
        ];

        return this.Collect(
            ranked,
            share,
            result.IsTruncated,
            (x, stop) => this.Metric(key, query, result, x.Series, x.Summary, now, stop),
            cancellationToken
        );
    }

    public NormalizedEvidence Logs(
        EvidenceCollectionKey key,
        SignalQuery query,
        LogSignalResult result,
        EvidenceShare share,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        // The entries of a stream share one label set, so it is cleaned only once.
        var known = new Dictionary<IReadOnlyDictionary<string, string>, CleanLabels>(ReferenceEqualityComparer.Instance);

        return this.Collect(
            result.Entries,
            share,
            result.IsTruncated,
            (x, stop) => IsWithin(query.TimeRange, x.Timestamp) ? this.Log(key, query, x, known, now, stop) : null,
            cancellationToken
        );
    }

    private NormalizedEvidence Collect<T>(
        IReadOnlyCollection<T> found,
        EvidenceShare share,
        bool isTruncated,
        Func<T, CancellationToken, EvidenceItem?> normalize,
        CancellationToken cancellationToken
    )
    {
        using var timeLimit = new CancellationTokenSource(this._maximumTime, this._timeProvider);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeLimit.Token);
        List<EvidenceItem> items = [];
        int bytes = 0;
        int withheld = 0;
        foreach (T value in found.Take(share.Items))
        {
            EvidenceItem? item;
            try
            {
                item = normalize(value, stop.Token);
            }
            catch (RegexMatchTimeoutException)
            {
                item = null;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new NormalizedEvidence(items, withheld, true);
            }

            if (item is null)
            {
                withheld++;
                continue;
            }

            bytes += Encoding.UTF8.GetByteCount(item.Content);
            if (bytes > share.Bytes)
            {
                return new NormalizedEvidence(items, withheld, true);
            }

            items.Add(item);
        }

        return new NormalizedEvidence(items, withheld, isTruncated || found.Count > share.Items);
    }

    private EvidenceItem? Metric(
        EvidenceCollectionKey key,
        SignalQuery query,
        MetricSignalResult result,
        MetricSeries series,
        CalculatedSummary summary,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        CleanLabels labels = this.Labels(series.Labels, query.ServiceLabel, cancellationToken);
        string content = EvidenceJson.Serialize(new MetricContent(
            series.MetricName is { } name ? this.Clean(name, cancellationToken) : null,
            result.Unit,
            labels.Values,
            labels.LeftOut,
            new ContentTimeRange(query.TimeRange.Start, query.TimeRange.End),
            result.Step.TotalSeconds,
            summary
        ));
        if (Encoding.UTF8.GetByteCount(content) > this._maximumItemBytes)
        {
            return null;
        }

        string service = labels.Values.GetValueOrDefault(query.ServiceLabel) ?? "unknown service";
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"{key.Signal} of {service}, {result.Unit}: average {summary.Average}, maximum {summary.Maximum} at {summary.MaximumAt:yyyy-MM-ddTHH:mm:ssZ}, last {summary.Last}."
        );

        return Item(key, EvidenceType.Metric, text, content, summary.MaximumAt, now);
    }

    private EvidenceItem? Log(
        EvidenceCollectionKey key,
        SignalQuery query,
        LogEntry entry,
        Dictionary<IReadOnlyDictionary<string, string>, CleanLabels> known,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (!known.TryGetValue(entry.Labels, out CleanLabels? labels))
        {
            labels = this.Labels(entry.Labels, query.ServiceLabel, cancellationToken);
            known.Add(entry.Labels, labels);
        }

        string? severity = SeverityLabels.Select(x => Severity(entry.Labels.GetValueOrDefault(x))).FirstOrDefault(x => x is not null);
        string? service = labels.Values.GetValueOrDefault(query.ServiceLabel);
        // Redaction comes before cutting, because a cut secret can stop looking like one.
        string message = this.Clean(entry.Message, cancellationToken);

        string Serialize(int length)
        {
            string cut = StorableText.Cut(message, length);

            return EvidenceJson.Serialize(new LogContent(
                entry.Timestamp.ToUniversalTime(),
                severity,
                service,
                cut,
                cut.Length < message.Length,
                labels.Values,
                labels.LeftOut
            ));
        }

        if (this.LargestThatFits(Math.Min(message.Length, this._maximumItemBytes), Serialize) is not { } content)
        {
            return null;
        }

        return Item(
            key,
            EvidenceType.Log,
            $"{severity ?? "Log"} from {service ?? "unknown service"}: {StorableText.Cut(message, SummaryMessageLength)}",
            content,
            entry.Timestamp,
            now
        );
    }

    private string? LargestThatFits(int length, Func<int, string> serialize)
    {
        string whole = serialize(length);
        if (this.Fits(whole))
        {
            return whole;
        }

        string? best = null;
        int low = 0;
        int high = length - 1;
        while (low <= high)
        {
            int middle = (low + high) / 2;
            string candidate = serialize(middle);
            if (this.Fits(candidate))
            {
                best = candidate;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return best;
    }

    private bool Fits(string content) => Encoding.UTF8.GetByteCount(content) <= this._maximumItemBytes;

    private CleanLabels Labels(
        IReadOnlyDictionary<string, string> labels,
        string serviceLabel,
        CancellationToken cancellationToken
    )
    {
        var clean = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach ((string name, string value) in labels
            .Where(x => x.Key.Length <= LabelMaxLength)
            .OrderBy(x => x.Key != serviceLabel)
            .ThenBy(x => x.Key, StringComparer.Ordinal)
            .Take(MaximumLabels))
        {
            // A value that is too long is masked, not cut: cutting before the redaction could hide a secret from it.
            clean[this.Clean(name, cancellationToken)] =
                value.Length > LabelMaxInputLength || this._redactor.IsSensitiveName(name)
                    ? SensitiveDataRedactor.Mask
                    : StorableText.Cut(this.Clean(value, cancellationToken), LabelMaxLength);
        }

        return new CleanLabels(clean, clean.Count < labels.Count ? labels.Count - clean.Count : null);
    }

    // NUL characters go first: without them two halves of a secret could join after the redaction.
    private string Clean(string value, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return this._redactor.Redact(StorableText.Cut(value, int.MaxValue));
    }

    private static bool IsWithin(QueryTimeRange range, DateTimeOffset timestamp) =>
        timestamp >= range.Start - TimestampTolerance && timestamp <= range.End + TimestampTolerance;

    private static EvidenceItem Item(
        EvidenceCollectionKey key,
        EvidenceType type,
        string summary,
        string content,
        DateTimeOffset eventTimestamp,
        DateTimeOffset now
    ) =>
        new(
            key.WorkspaceId,
            key.InvestigationId,
            key.IntegrationId,
            type,
            key.Signal,
            key.Source,
            summary,
            content,
            eventTimestamp,
            now,
            key.RequestId
        );

    private static CalculatedSummary? Summarize(IReadOnlyList<MetricSample> samples, QueryTimeRange range)
    {
        MetricSample[] usable = [.. samples.Where(x => double.IsFinite(x.Value) && IsWithin(range, x.Timestamp)).OrderBy(x => x.Timestamp)];
        if (usable.Length == 0)
        {
            return null;
        }

        double first = usable[0].Value;
        double last = usable[^1].Value;
        MetricSample peak = usable.MaxBy(x => x.Value)!;
        double average = usable.Average(x => x.Value);
        double change = (last - first) / Math.Abs(first) * 100;

        return new CalculatedSummary(
            Round(usable.Min(x => x.Value)),
            Round(peak.Value),
            peak.Timestamp.ToUniversalTime(),
            Round(double.IsFinite(average) ? average : usable.Average(x => x.Value / usable.Length) * usable.Length),
            Round(first),
            Round(last),
            double.IsFinite(change) ? Math.Round(change, 1) : null,
            usable.Length,
            samples.Count - usable.Length
        );
    }

    private static double Round(double value) => double.Parse(value.ToString("G6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static string LabelKey(IReadOnlyDictionary<string, string> labels) =>
        string.Join('\n', labels.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key}={x.Value}"));

    private static string? Severity(string? level) =>
        level?.Trim().ToUpperInvariant() switch
        {
            "TRACE" => "Trace",
            "DEBUG" => "Debug",
            "INFO" or "INFORMATION" or "NOTICE" => "Information",
            "WARN" or "WARNING" => "Warning",
            "ERR" or "ERROR" => "Error",
            "FATAL" or "CRITICAL" or "CRIT" or "ALERT" or "EMERG" or "EMERGENCY" or "PANIC" => "Critical",
            _ => null,
        };

    private sealed record CleanLabels(SortedDictionary<string, string> Values, int? LeftOut);
}
