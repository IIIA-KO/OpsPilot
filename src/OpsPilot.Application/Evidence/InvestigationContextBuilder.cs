using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.Evidence;

public sealed record InvestigationContext(
    string Json,
    IReadOnlyList<Guid> EvidenceIds,
    int TotalEvidenceCount,
    IReadOnlySet<Guid> MetricIds,
    bool IsIncomplete
)
{
    // Models make mistakes when they copy a UUID, so they see the position in EvidenceIds instead.
    public static string NameOf(int index) => string.Create(CultureInfo.InvariantCulture, $"E{index + 1}");
}

public sealed class InvestigationContextBuilder
{
    // Room for the sentence that says how much evidence was left out.
    private const int ReducedNoteLength = 200;

    // Otherwise a context that is already full would leave out exactly what the AI asked for.
    private const double ShareOfRequestedEvidence = 0.4;

    // The AI chose the service names, so a long list must not push the evidence out.
    private const double ShareOfRequestList = 0.2;

    private static readonly EvidenceSignal[] Priority =
        [EvidenceSignal.ErrorRate, EvidenceSignal.ErrorLogs, EvidenceSignal.Latency, EvidenceSignal.RequestRate];

    private readonly IEvidenceRepository _evidence;
    private readonly SensitiveDataRedactor _redactor;
    private readonly EvidenceOptions _options;

    public InvestigationContextBuilder(
        IEvidenceRepository evidence,
        SensitiveDataRedactor redactor,
        EvidenceOptions options
    )
    {
        this._evidence = evidence;
        this._redactor = redactor;
        this._options = options;
    }

    public async Task<InvestigationContext> BuildAsync(
        InvestigationDetails investigation,
        int characterBudget,
        CancellationToken cancellationToken,
        EvidenceAllowance? allowance = null
    )
    {
        ArgumentNullException.ThrowIfNull(investigation);

        return this.Build(
            investigation,
            Math.Min(characterBudget, this._options.MaximumContextCharacters),
            Distinct(await this._evidence.ListItemsAsync(investigation.WorkspaceId, investigation.Id, cancellationToken)),
            await this._evidence.ListCollectionsAsync(investigation.WorkspaceId, investigation.Id, cancellationToken),
            await this._evidence.ListRequestsAsync(investigation.WorkspaceId, investigation.Id, cancellationToken),
            allowance,
            cancellationToken
        );
    }

    private InvestigationContext Build(
        InvestigationDetails investigation,
        int maximumCharacters,
        List<EvidenceItem> items,
        IReadOnlyList<EvidenceCollection> collections,
        IReadOnlyList<EvidenceRequest> requests,
        EvidenceAllowance? allowance,
        CancellationToken cancellationToken
    )
    {
        EvidenceCollection[] ordered = [.. collections.OrderBy(x => x.IntegrationId).ThenBy(x => x.Signal)];
        List<string> limitations = [.. ordered.SelectMany(x => Limitations(x, investigation.To)), .. requests.SelectMany(Limitations)];
        var header = new ContextInvestigation(
            investigation.Id,
            this.Redact(investigation.Title),
            investigation.Description is { } description ? this.Redact(description) : null,
            investigation.ServiceName is { } service ? this.Redact(service) : null,
            new ContentTimeRange(investigation.From.ToUniversalTime(), investigation.To.ToUniversalTime())
        );
        ContextSource[] sources =
            [.. ordered.Select(x => new ContextSource(x.IntegrationId, x.Source, x.Signal, x.Outcome, x.ItemCount))];
        ContextRequests? asked = requests.Count == 0 ? null : this.Describe(requests, (int)(maximumCharacters * ShareOfRequestList));

        string Serialize(IReadOnlyList<ContextEvidence> evidence) =>
            EvidenceJson.Serialize(new ContextDocument(
                header,
                evidence,
                new ContextMetadata(items.Count, evidence.Count, sources, limitations, asked),
                allowance
            ));

        int free = maximumCharacters - Serialize([]).Length - ReducedNoteLength;
        List<ContextEvidence> included = [];
        List<EvidenceItem> includedItems = [];

        int Include(IEnumerable<EvidenceItem> candidates, int space)
        {
            foreach (EvidenceItem item in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (this.Clean(item, InvestigationContext.NameOf(included.Count)) is not { } evidence)
                {
                    continue;
                }

                int length = EvidenceJson.Serialize(evidence).Length + 1;
                if (length <= space)
                {
                    space -= length;
                    included.Add(evidence);
                    includedItems.Add(item);
                }
            }

            return space;
        }

        int reserved = (int)(free * ShareOfRequestedEvidence);
        free -= reserved - Include(Prioritize(items.Where(x => x.RequestId is not null)), reserved);
        // What did not fit into the reserved space competes with the rest.
        HashSet<Guid> reservedIds = [.. includedItems.Select(x => x.Id)];
        Include(Prioritize(items.Where(x => !reservedIds.Contains(x.Id))), free);

        if (included.Count < items.Count)
        {
            limitations.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"The context was reduced: {items.Count - included.Count} of {items.Count} evidence items were left out."
            ));
        }

        return new InvestigationContext(
            Serialize(included),
            [.. includedItems.Select(x => x.Id)],
            items.Count,
            includedItems.Where(x => x.Type == EvidenceType.Metric).Select(x => x.Id).ToHashSet(),
            included.Count < items.Count
                || ordered.Any(x => x.Outcome == CollectionOutcome.Failed || x.IsTruncated || x.WithheldCount > 0)
                // A cut answer is normal for logs of every level, so it does not count as a gap.
                || requests.Any(x => x.Outcome != EvidenceRequestOutcome.Rejected && (x.ErrorCode is not null || x.WithheldCount > 0))
        );
    }

    // An answer can repeat a stored line. With two IDs it would count as two pieces of evidence, and the requested one is
    // kept, so that it gets the reserved space.
    private static List<EvidenceItem> Distinct(IReadOnlyList<EvidenceItem> items)
    {
        HashSet<(Guid?, string)> repeated = [.. items.Where(x => x.RequestId is not null).Select(Key)];
        HashSet<(Guid?, string)> seen = [];

        return [.. items.Where(x => !repeated.Contains(Key(x)) || x.RequestId is not null && seen.Add(Key(x)))];

        static (Guid?, string) Key(EvidenceItem item) => (item.SourceIntegrationId, item.ContentHash);
    }

    // Takes one item of each signal in turn, so that no signal can use up the space of the others.
    private static IEnumerable<EvidenceItem> Prioritize(IEnumerable<EvidenceItem> items) =>
        items
            .GroupBy(x => (x.Signal, x.RequestId))
            .SelectMany(group => group
                .OrderByDescending(Peak)
                .ThenBy(x => x.EventTimestamp ?? DateTimeOffset.MaxValue)
                .ThenBy(x => x.ContentHash, StringComparer.Ordinal)
                .ThenBy(x => x.Id)
                .Select((item, turn) => (Item: item, Turn: turn, Rank: Rank(group.Key.Signal))))
            .OrderBy(x => x.Turn)
            .ThenBy(x => x.Rank)
            .Select(x => x.Item);

    // The highest metric series come first. Logs have no peak and stay in time order.
    private static double Peak(EvidenceItem item) =>
        item.Type == EvidenceType.Metric
            ? JsonElement.Parse(item.Content).GetProperty("calculatedSummary").GetProperty("maximum").GetDouble()
            : 0;

    private static int Rank(EvidenceSignal? signal) =>
        signal is { } known && Array.IndexOf(Priority, known) is >= 0 and int index ? index : Priority.Length;

    private static IEnumerable<string> Limitations(EvidenceCollection collection, DateTimeOffset windowEnd)
    {
        string subject = $"{collection.Signal} from {collection.Source} ({collection.IntegrationId})";
        if (collection.Outcome == CollectionOutcome.Failed)
        {
            yield return $"{subject} is missing: {collection.ErrorMessage}";
        }

        if (collection.Outcome == CollectionOutcome.NoData)
        {
            yield return $"{subject} returned no data. The source may not record this signal.";
        }

        if (collection.Outcome != CollectionOutcome.Failed && collection.CollectedAt < windowEnd)
        {
            yield return string.Create(
                CultureInfo.InvariantCulture,
                $"{subject} is incomplete: it was collected at {collection.CollectedAt:yyyy-MM-ddTHH:mm:ssZ}, before the incident window ended."
            );
        }

        if (collection.IsTruncated)
        {
            yield return collection.Signal == EvidenceSignal.ErrorLogs
                ? $"{subject} is incomplete: only the earliest entries of the time range were kept."
                : $"{subject} is incomplete: there was more data than the limits allow.";
        }

        if (collection.WithheldCount > 0)
        {
            yield return string.Create(
                CultureInfo.InvariantCulture,
                $"{subject} is incomplete: {collection.WithheldCount} item(s) were left out, because they could not be made safe to store or lay outside the time range."
            );
        }
    }

    // Names the request by its number: the report trusts this list, and the service name is text of the AI.
    private static IEnumerable<string> Limitations(EvidenceRequest request, int index)
    {
        string subject = string.Create(CultureInfo.InvariantCulture, $"The answer to evidence request {index + 1}");
        if (request.Outcome != EvidenceRequestOutcome.Rejected && request.ErrorMessage is { } message)
        {
            yield return request.Outcome == EvidenceRequestOutcome.Failed
                ? $"{subject} is missing: {message}"
                : $"{subject} is incomplete: one source failed: {message}";
        }

        if (request.IsTruncated)
        {
            yield return request.CoveredUntil is { } until
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"{subject} is incomplete: only the earliest entries were kept, up to {until:yyyy-MM-ddTHH:mm:ssZ}."
                )
                : $"{subject} is incomplete: there was more data than the limits allow.";
        }

        if (request.WithheldCount > 0)
        {
            yield return string.Create(
                CultureInfo.InvariantCulture,
                $"{subject} is incomplete: {request.WithheldCount} item(s) could not be made safe to store or lay outside the time range."
            );
        }
    }

    // Of the rejected ones only the reason and the number: their text is free text of the AI.
    private ContextRequests Describe(IReadOnlyList<EvidenceRequest> requests, int maximumCharacters)
    {
        List<ContextRequest> answered = [];
        foreach ((int index, EvidenceRequest request) in requests.Index().Where(x => x.Item.Outcome != EvidenceRequestOutcome.Rejected))
        {
            ContextRequest described = this.Describe(request, index + 1);
            maximumCharacters -= EvidenceJson.Serialize(described).Length;
            if (maximumCharacters < 0)
            {
                break;
            }

            answered.Add(described);
        }

        return new ContextRequests(
            answered,
            requests.Where(x => x.Outcome == EvidenceRequestOutcome.Rejected)
                .GroupBy(x => x.ErrorMessage ?? "")
                .Select(x => new ContextRejection(x.Key, x.Count()))
                .ToArray()
        );
    }

    private ContextRequest Describe(EvidenceRequest request, int number) =>
        new(
            number,
            request.Signal is { } signal ? this.Redact(signal) : null,
            request.ServiceName is { } service ? this.Redact(service) : null,
            request.From,
            request.To,
            request.Outcome,
            request.ItemCount,
            request.CoveredUntil,
            request.ErrorMessage
        );

    // The operator can add a rule after the evidence was stored, so it is redacted again before it is sent.
    private ContextEvidence? Clean(EvidenceItem item, string name)
    {
        try
        {
            JsonNode stored = JsonNode.Parse(item.Content)!;
            JsonNode content = this.Clean(stored)!;

            return new ContextEvidence(
                name,
                item.Type,
                item.Signal,
                item.Source,
                item.SourceIntegrationId,
                item.EventTimestamp,
                // The summary repeats the start of the content and can end inside a secret, where no rule finds it.
                item.Summary is { } summary && JsonNode.DeepEquals(stored, content) ? this._redactor.Redact(summary) : null,
                content
            );
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    private JsonNode? Clean(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject values:
                var clean = new JsonObject();
                foreach ((string name, JsonNode? value) in values)
                {
                    clean[this._redactor.Redact(name)] =
                        value is JsonValue && this._redactor.IsSensitiveName(name) ? SensitiveDataRedactor.Mask : this.Clean(value);
                }

                return clean;
            case JsonArray items:
                return new JsonArray([.. items.Select(this.Clean)]);
            case JsonValue value when value.GetValueKind() == JsonValueKind.String:
                return JsonValue.Create(this._redactor.Redact(value.GetValue<string>()));
            default:
                return node?.DeepClone();
        }
    }

    private string Redact(string value)
    {
        try
        {
            return this._redactor.Redact(value);
        }
        catch (RegexMatchTimeoutException)
        {
            return SensitiveDataRedactor.Mask;
        }
    }

    private sealed record ContextDocument(
        ContextInvestigation Investigation,
        IReadOnlyList<ContextEvidence> Evidence,
        ContextMetadata CollectionMetadata,
        EvidenceAllowance? Allowance
    );

    private sealed record ContextInvestigation(
        Guid Id,
        string Title,
        string? Description,
        string? ServiceName,
        ContentTimeRange IncidentWindow
    );

    private sealed record ContextEvidence(
        string Id,
        EvidenceType Type,
        EvidenceSignal? Signal,
        string Source,
        Guid? SourceIntegrationId,
        DateTimeOffset? Timestamp,
        string? Summary,
        JsonNode Content
    );

    private sealed record ContextMetadata(
        int TotalEvidenceCount,
        int IncludedEvidenceCount,
        IReadOnlyList<ContextSource> Sources,
        IReadOnlyList<string> Limitations,
        ContextRequests? EvidenceRequests
    );

    private sealed record ContextRequests(IReadOnlyList<ContextRequest> Answered, IReadOnlyList<ContextRejection> Rejected);

    private sealed record ContextRejection(string Reason, int Count);

    private sealed record ContextRequest(
        int Number,
        string? Signal,
        string? Service,
        DateTimeOffset? From,
        DateTimeOffset? To,
        EvidenceRequestOutcome Outcome,
        int ItemCount,
        DateTimeOffset? CoveredUntil,
        string? Message
    );

    private sealed record ContextSource(
        Guid IntegrationId,
        string Provider,
        EvidenceSignal Signal,
        CollectionOutcome Outcome,
        int ItemCount
    );
}
