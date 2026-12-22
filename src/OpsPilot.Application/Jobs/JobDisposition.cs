using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Jobs;

public enum JobDispositionKind
{
    Keep = 0,
    Complete = 1,
    Cancel = 2,
    Fail = 3,
    Retry = 4,
}

public sealed record JobError(string Code, string Message)
{
    public const int CodeMaxLength = 100;
    public const int MessageMaxLength = 1000;
}

public sealed record JobDisposition(JobDispositionKind Kind, JobError? Error = null, DateTimeOffset? AvailableAt = null)
{
    public static readonly JobDisposition Keep = new(JobDispositionKind.Keep);
    public static readonly JobDisposition Complete = new(JobDispositionKind.Complete);
    public static readonly JobDisposition Cancel = new(JobDispositionKind.Cancel);

    public static JobDisposition CancelBecause(JobError error) => new(JobDispositionKind.Cancel, error);

    public static JobDisposition Fail(JobError error) => new(JobDispositionKind.Fail, error);

    public static JobDisposition Retry(JobError error, DateTimeOffset availableAt) =>
        new(JobDispositionKind.Retry, error, availableAt);
}

public sealed record JobWriteResult(bool LeaseHeld, JobDispositionKind? Disposition, InvestigationStatus? Status)
{
    public static readonly JobWriteResult LeaseLost = new(false, null, null);

    public static JobWriteResult Written(JobDispositionKind disposition, InvestigationStatus status) =>
        new(true, disposition, status);
}
