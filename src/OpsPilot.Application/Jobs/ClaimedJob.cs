namespace OpsPilot.Application.Jobs;

public sealed record ClaimedJob(
    Guid Id,
    JobType Type,
    Guid WorkspaceId,
    Guid InvestigationId,
    Guid InitiatedByUserId,
    string LeaseToken,
    int Attempts,
    int MaxAttempts,
    Guid? AIProviderId = null
);

public sealed record HeartbeatResult(bool LeaseHeld, bool CancellationRequested);
