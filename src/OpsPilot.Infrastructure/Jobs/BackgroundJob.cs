namespace OpsPilot.Infrastructure.Jobs;

internal enum BackgroundJobStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
    Cancelled = 4,
}

internal sealed class BackgroundJob
{
    public const string RunInvestigation = "RunInvestigation";

    public const int LeaseTokenMaxLength = 150;

    public Guid Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public Guid InvestigationId { get; set; }

    public Guid InitiatedByUserId { get; set; }

    public string JobType { get; set; } = RunInvestigation;

    public BackgroundJobStatus Status { get; set; }

    public int Attempts { get; set; }

    public int MaxAttempts { get; set; }

    public DateTimeOffset AvailableAt { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public string? LockedBy { get; set; }

    public DateTimeOffset? HeartbeatAt { get; set; }

    public string? LastErrorCode { get; set; }

    public string? LastErrorMessage { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}
