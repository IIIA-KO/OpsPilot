namespace OpsPilot.Domain.Analysis;

public sealed record AnalysisUsage(int? InputTokens, int? OutputTokens, TimeSpan Duration);

public sealed class InvestigationResult
{
    public const int SchemaVersionMaxLength = 20;

    private InvestigationResult()
    {
        this.Origin = null!;
        this.SchemaVersion = string.Empty;
        this.Content = string.Empty;
    }

    public InvestigationResult(
        Guid workspaceId,
        Guid investigationId,
        int version,
        AnalysisOrigin origin,
        string schemaVersion,
        string content,
        AnalysisUsage usage,
        DateTimeOffset now
    )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(content);
        ArgumentNullException.ThrowIfNull(usage);

        this.Id = Guid.CreateVersion7(now);
        this.WorkspaceId = workspaceId;
        this.InvestigationId = investigationId;
        this.Version = version;
        this.Origin = origin;
        this.SchemaVersion = StorableText.Cut(schemaVersion, SchemaVersionMaxLength);
        this.Content = content;
        this.InputTokens = usage.InputTokens;
        this.OutputTokens = usage.OutputTokens;
        this.DurationMilliseconds = (long)usage.Duration.TotalMilliseconds;
        this.CreatedAt = now.ToUniversalTime();
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public int Version { get; }

    public AnalysisOrigin Origin { get; private init; }

    public string SchemaVersion { get; }

    public string Content { get; }

    public int? InputTokens { get; }

    public int? OutputTokens { get; }

    public long DurationMilliseconds { get; }

    public DateTimeOffset CreatedAt { get; }
}
