namespace OpsPilot.Domain.Analysis;

public enum AnalysisRequestPurpose
{
    Analysis = 0,
    EvidenceRequests = 1,
}

public sealed class AnalysisRequest
{
    private AnalysisRequest()
    {
        this.Origin = null!;
        this.Context = string.Empty;
        this.EvidenceIds = [];
    }

    public AnalysisRequest(
        Guid workspaceId,
        Guid investigationId,
        Guid jobId,
        AnalysisRequestPurpose purpose,
        AnalysisOrigin origin,
        string context,
        IReadOnlyCollection<Guid> evidenceIds,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentException.ThrowIfNullOrWhiteSpace(context);
        ArgumentNullException.ThrowIfNull(evidenceIds);

        this.Id = Guid.CreateVersion7(now);
        this.WorkspaceId = workspaceId;
        this.InvestigationId = investigationId;
        this.JobId = jobId;
        this.Purpose = purpose;
        this.Origin = origin;
        this.Context = context;
        this.EvidenceIds = [.. evidenceIds];
        this.CreatedAt = now.ToUniversalTime();
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public Guid JobId { get; }

    public AnalysisRequestPurpose Purpose { get; }

    public AnalysisOrigin Origin { get; private init; }

    public string Context { get; }

    public IReadOnlyList<Guid> EvidenceIds { get; }

    public DateTimeOffset CreatedAt { get; }
}
