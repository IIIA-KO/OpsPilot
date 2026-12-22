namespace OpsPilot.Application.Investigations.ProcessInvestigation;

public enum ProcessingOutcome
{
    Completed = 0,
    Cancelled = 1,
    Failed = 2,
    RetryScheduled = 3,
    LeaseLost = 4,
    AccessRevoked = 5,
}

public sealed record ProcessingResult(ProcessingOutcome Outcome, Exception? Exception = null);
