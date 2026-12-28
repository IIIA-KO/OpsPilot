namespace OpsPilot.Domain.Analysis;

// The database stores the names.
public enum AnalysisRunStatus
{
    Pending = 0,
    Completed = 1,
    Failed = 2,
}

// One more analysis of the kept evidence. The investigation itself stays completed.
public sealed class AnalysisRun
{
    public const int ProviderNameMaxLength = 150;
    public const int FailureCodeMaxLength = 100;
    public const int FailureMessageMaxLength = 500;

    private AnalysisRun()
    {
        this.ProviderName = string.Empty;
    }

    public AnalysisRun(
        Guid workspaceId,
        Guid investigationId,
        Guid jobId,
        Guid providerId,
        string providerName,
        Guid requestedByUserId,
        DateTimeOffset now
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);

        this.Id = Guid.CreateVersion7(now);
        this.WorkspaceId = workspaceId;
        this.InvestigationId = investigationId;
        this.JobId = jobId;
        this.ProviderId = providerId;
        this.ProviderName = StorableText.Cut(providerName, ProviderNameMaxLength);
        this.RequestedByUserId = requestedByUserId;
        this.CreatedAt = now;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public Guid InvestigationId { get; }

    public Guid JobId { get; }

    public Guid ProviderId { get; }

    public string ProviderName { get; }

    public Guid RequestedByUserId { get; }

    public AnalysisRunStatus Status { get; private set; }

    public int? ResultVersion { get; private set; }

    public string? FailureCode { get; private set; }

    public string? FailureMessage { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? FinishedAt { get; private set; }

    public Result Complete(int resultVersion, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(resultVersion, 1);

        if (this.Status != AnalysisRunStatus.Pending)
        {
            return AnalysisErrors.RunFinished;
        }

        this.Status = AnalysisRunStatus.Completed;
        this.ResultVersion = resultVersion;
        this.FinishedAt = now;

        return new Success();
    }

    public Result Fail(string code, string message, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        if (this.Status != AnalysisRunStatus.Pending)
        {
            return AnalysisErrors.RunFinished;
        }

        this.Status = AnalysisRunStatus.Failed;
        this.FailureCode = StorableText.Cut(code, FailureCodeMaxLength);
        this.FailureMessage = StorableText.Cut(message, FailureMessageMaxLength);
        this.FinishedAt = now;

        return new Success();
    }
}
