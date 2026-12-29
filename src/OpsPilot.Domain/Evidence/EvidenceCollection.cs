namespace OpsPilot.Domain.Evidence;

public enum CollectionOutcome
{
    Collected = 0,
    NoData = 1,
    Failed = 2,
}

public sealed class EvidenceCollection
{
    public const int ErrorCodeMaxLength = 100;
    public const int ErrorMessageMaxLength = 1000;
    public const int QueryMaxLength = 8000;

    private EvidenceCollection()
    {
        this.Source = string.Empty;
    }

    private EvidenceCollection(EvidenceCollectionKey key, CollectionOutcome outcome, DateTimeOffset now)
    {
        this.WorkspaceId = key.WorkspaceId;
        this.InvestigationId = key.InvestigationId;
        this.IntegrationId = key.IntegrationId;
        this.Signal = key.Signal;
        this.Source = StorableText.Cut(key.Source, EvidenceItem.SourceMaxLength);
        this.JobId = key.JobId;
        this.Outcome = outcome;
        this.CollectedAt = now;
    }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public Guid IntegrationId { get; }

    public EvidenceSignal Signal { get; }

    public string Source { get; }

    public Guid JobId { get; }

    public CollectionOutcome Outcome { get; }

    public string? ErrorCode { get; private init; }

    public string? ErrorMessage { get; private init; }

    public string? Query { get; private init; }

    public int ItemCount { get; private init; }

    public int WithheldCount { get; private init; }

    public bool IsTruncated { get; private init; }

    public DateTimeOffset CollectedAt { get; }

    public static EvidenceCollection Finished(
        EvidenceCollectionKey key,
        string query,
        int itemCount,
        int withheldCount,
        bool isTruncated,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(query);

        bool hasData = itemCount > 0 || withheldCount > 0 || isTruncated;

        return new EvidenceCollection(key, hasData ? CollectionOutcome.Collected : CollectionOutcome.NoData, now)
        {
            Query = StorableText.Cut(query, QueryMaxLength),
            ItemCount = itemCount,
            WithheldCount = withheldCount,
            IsTruncated = isTruncated,
        };
    }

    public static EvidenceCollection Failed(EvidenceCollectionKey key, Error error, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(error);

        return new EvidenceCollection(key, CollectionOutcome.Failed, now)
        {
            ErrorCode = StorableText.Cut(error.Code, ErrorCodeMaxLength),
            ErrorMessage = StorableText.Cut(error.Description, ErrorMessageMaxLength),
        };
    }
}

public sealed record EvidenceCollectionKey(
    Guid WorkspaceId,
    Guid InvestigationId,
    Guid IntegrationId,
    EvidenceSignal Signal,
    string Source,
    Guid JobId,
    Guid? RequestId = null
);
