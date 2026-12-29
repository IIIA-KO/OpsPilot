namespace OpsPilot.Domain.Evidence;

public enum EvidenceRequestOutcome
{
    Collected = 0,
    NoData = 1,
    Failed = 2,
    Rejected = 3,
}

// What the AI asked for, exactly as it asked, so that a rejected request can be stored too.
public sealed record RequestedEvidence(
    string? Signal,
    string? ServiceName,
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? Reason
);

public sealed record EvidenceRequestKey(Guid Id, Guid WorkspaceId, Guid InvestigationId, Guid JobId, int Round, int Position);

public sealed record EvidenceRequestAnswer(
    string Query,
    int ItemCount,
    int WithheldCount,
    bool IsTruncated,
    DateTimeOffset? CoveredUntil,
    Error? PartialFailure = null
);

public sealed class EvidenceRequest
{
    public const int SignalMaxLength = 100;
    public const int ServiceNameMaxLength = 200;
    public const int ReasonMaxLength = 1000;

    private EvidenceRequest()
    {
    }

    private EvidenceRequest(
        EvidenceRequestKey key,
        RequestedEvidence requested,
        EvidenceRequestOutcome outcome,
        DateTimeOffset now
    )
    {
        this.Id = key.Id;
        this.WorkspaceId = key.WorkspaceId;
        this.InvestigationId = key.InvestigationId;
        this.JobId = key.JobId;
        this.Round = key.Round;
        this.Position = key.Position;
        this.Signal = Cut(requested.Signal, SignalMaxLength);
        this.ServiceName = Cut(requested.ServiceName, ServiceNameMaxLength);
        this.From = requested.From?.ToUniversalTime();
        this.To = requested.To?.ToUniversalTime();
        this.Reason = Cut(requested.Reason, ReasonMaxLength);
        this.Outcome = outcome;
        this.CreatedAt = now.ToUniversalTime();
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public Guid JobId { get; }

    public int Round { get; }

    public int Position { get; }

    public string? Signal { get; }

    public string? ServiceName { get; }

    public DateTimeOffset? From { get; }

    public DateTimeOffset? To { get; }

    public string? Reason { get; }

    public EvidenceRequestOutcome Outcome { get; }

    public string? ErrorCode { get; private init; }

    public string? ErrorMessage { get; private init; }

    public string? Query { get; private init; }

    public int ItemCount { get; private init; }

    public int WithheldCount { get; private init; }

    public bool IsTruncated { get; private init; }

    public DateTimeOffset? CoveredUntil { get; private init; }

    public DateTimeOffset CreatedAt { get; }

    public static EvidenceRequest Answered(
        EvidenceRequestKey key,
        RequestedEvidence requested,
        EvidenceRequestAnswer answer,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(answer);

        bool hasData = answer.ItemCount > 0 || answer.WithheldCount > 0 || answer.IsTruncated;

        return new EvidenceRequest(
            key,
            requested,
            hasData ? EvidenceRequestOutcome.Collected : EvidenceRequestOutcome.NoData,
            now
        )
        {
            Query = StorableText.Cut(answer.Query, EvidenceCollection.QueryMaxLength),
            ItemCount = answer.ItemCount,
            WithheldCount = answer.WithheldCount,
            IsTruncated = answer.IsTruncated,
            CoveredUntil = answer.CoveredUntil?.ToUniversalTime(),
            ErrorCode = Cut(answer.PartialFailure?.Code, EvidenceCollection.ErrorCodeMaxLength),
            ErrorMessage = Cut(answer.PartialFailure?.Description, EvidenceCollection.ErrorMessageMaxLength),
        };
    }

    public static EvidenceRequest Failed(EvidenceRequestKey key, RequestedEvidence requested, Error error, DateTimeOffset now) =>
        WithError(key, requested, EvidenceRequestOutcome.Failed, error, now);

    public static EvidenceRequest Rejected(EvidenceRequestKey key, RequestedEvidence requested, Error error, DateTimeOffset now) =>
        WithError(key, requested, EvidenceRequestOutcome.Rejected, error, now);

    private static EvidenceRequest WithError(
        EvidenceRequestKey key,
        RequestedEvidence requested,
        EvidenceRequestOutcome outcome,
        Error error,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(error);

        return new EvidenceRequest(key, requested, outcome, now)
        {
            ErrorCode = StorableText.Cut(error.Code, EvidenceCollection.ErrorCodeMaxLength),
            ErrorMessage = StorableText.Cut(error.Description, EvidenceCollection.ErrorMessageMaxLength),
        };
    }

    private static string? Cut(string? value, int maximumLength) =>
        value is null ? null : StorableText.Cut(value, maximumLength);
}
