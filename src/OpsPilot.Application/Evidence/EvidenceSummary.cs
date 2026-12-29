using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.Evidence;

// Lists leave out the content of logs, which can be large. A reader opens them one at a time.
public sealed record EvidenceSummary(
    Guid Id,
    EvidenceType Type,
    EvidenceSignal? Signal,
    string Source,
    Guid? IntegrationId,
    string? Summary,
    string? Content,
    DateTimeOffset? EventTimestamp,
    DateTimeOffset CollectedAt,
    Guid? RequestId
)
{
    public static EvidenceSummary FromItem(EvidenceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new EvidenceSummary(
            item.Id,
            item.Type,
            item.Signal,
            item.Source,
            item.SourceIntegrationId,
            item.Summary,
            item.Content,
            item.EventTimestamp,
            item.CollectedAt,
            item.RequestId
        );
    }
}
