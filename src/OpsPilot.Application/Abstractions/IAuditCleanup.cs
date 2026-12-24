namespace OpsPilot.Application.Abstractions;

public interface IAuditCleanup
{
    Task<int> RemoveOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
