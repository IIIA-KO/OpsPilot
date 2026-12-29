using System.Security.Cryptography;
using System.Text;

namespace OpsPilot.Domain.Evidence;

public sealed class EvidenceItem
{
    public const int SourceMaxLength = 100;
    public const int SummaryMaxLength = 1000;
    public const int ContentHashMaxLength = 128;

    private EvidenceItem()
    {
        this.Source = string.Empty;
        this.Content = string.Empty;
        this.ContentHash = string.Empty;
    }

    public EvidenceItem(
        Guid workspaceId,
        Guid investigationId,
        Guid? sourceIntegrationId,
        EvidenceType type,
        EvidenceSignal? signal,
        string source,
        string? summary,
        string content,
        DateTimeOffset? eventTimestamp,
        DateTimeOffset collectedAt,
        Guid? requestId = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        this.Id = Guid.CreateVersion7(collectedAt);
        this.WorkspaceId = workspaceId;
        this.InvestigationId = investigationId;
        this.SourceIntegrationId = sourceIntegrationId;
        this.Type = type;
        this.Signal = signal;
        this.Source = StorableText.Cut(source, SourceMaxLength);
        this.Summary = summary is null ? null : StorableText.Cut(summary, SummaryMaxLength);
        this.Content = content;
        this.ContentHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        this.EventTimestamp = eventTimestamp?.ToUniversalTime();
        this.CollectedAt = collectedAt.ToUniversalTime();
        this.CreatedAt = this.CollectedAt;
        this.RequestId = requestId;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public Guid? SourceIntegrationId { get; }

    public EvidenceType Type { get; }

    public EvidenceSignal? Signal { get; }

    public string Source { get; }

    public string? Summary { get; }

    public string Content { get; }

    public string ContentHash { get; }

    public DateTimeOffset? EventTimestamp { get; }

    public DateTimeOffset CollectedAt { get; }

    public DateTimeOffset CreatedAt { get; }

    public Guid? RequestId { get; }
}
