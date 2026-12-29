using System.Text.Json;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Evidence.ListEvidence;
using OpsPilot.Application.Evidence.ListEvidenceCollections;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Api.Evidence;

// Content is null for logs in the list.
internal sealed record EvidenceResponse(
    Guid Id,
    string Type,
    string? Signal,
    string Source,
    Guid? IntegrationId,
    string? Summary,
    DateTimeOffset? Timestamp,
    DateTimeOffset CollectedAt,
    Guid? RequestId,
    JsonElement? Content
)
{
    public static EvidenceResponse From(EvidenceSummary item) =>
        new(
            item.Id,
            TypeName(item.Type),
            item.Signal is { } signal ? SignalName(signal) : null,
            item.Source,
            item.IntegrationId,
            item.Summary,
            item.EventTimestamp,
            item.CollectedAt,
            item.RequestId,
            item.Content is { } content ? JsonElement.Parse(content) : null
        );

    public static string SignalName(EvidenceSignal signal) =>
        signal switch
        {
            EvidenceSignal.RequestRate => "request-rate",
            EvidenceSignal.ErrorRate => "error-rate",
            EvidenceSignal.Latency => "latency",
            EvidenceSignal.ErrorLogs => "error-logs",
            EvidenceSignal.Logs => "logs",
            _ => throw new ArgumentOutOfRangeException(nameof(signal), signal, null),
        };

    private static string TypeName(EvidenceType type) =>
        type switch
        {
            EvidenceType.Log => "log",
            EvidenceType.Metric => "metric",
            EvidenceType.Trace => "trace",
            EvidenceType.Event => "event",
            EvidenceType.Context => "context",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
}

internal sealed record EvidenceListResponse(IReadOnlyList<EvidenceResponse> Items)
{
    public static EvidenceListResponse From(EvidenceList list) => new([.. list.Items.Select(EvidenceResponse.From)]);
}

internal sealed record EvidenceCollectionFailureResponse(string Code, string? Message);

internal sealed record EvidenceCollectionResponse(
    Guid IntegrationId,
    string Source,
    string Signal,
    string Outcome,
    EvidenceCollectionFailureResponse? Error,
    int ItemCount,
    int WithheldCount,
    bool IsTruncated,
    DateTimeOffset CollectedAt
);

internal sealed record EvidenceCollectionListResponse(IReadOnlyList<EvidenceCollectionResponse> Items)
{
    public static EvidenceCollectionListResponse From(EvidenceCollectionList list) =>
        new([
            .. list.Items
                .OrderBy(x => x.Source, StringComparer.Ordinal)
                .ThenBy(x => x.IntegrationId)
                .ThenBy(x => x.Signal)
                .Select(x => new EvidenceCollectionResponse(
                    x.IntegrationId,
                    x.Source,
                    EvidenceResponse.SignalName(x.Signal),
                    x.Outcome switch
                    {
                        CollectionOutcome.Collected => "collected",
                        CollectionOutcome.NoData => "no-data",
                        CollectionOutcome.Failed => "failed",
                        _ => throw new ArgumentOutOfRangeException(nameof(list), x.Outcome, null),
                    },
                    x.ErrorCode is { } code ? new EvidenceCollectionFailureResponse(code, x.ErrorMessage) : null,
                    x.ItemCount,
                    x.WithheldCount,
                    x.IsTruncated,
                    x.CollectedAt
                )),
        ]);
}
