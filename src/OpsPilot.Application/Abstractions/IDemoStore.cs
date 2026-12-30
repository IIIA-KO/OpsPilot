namespace OpsPilot.Application.Abstractions;

public sealed record DemoSignInAccount(Guid UserId, string SecurityStamp);

public sealed record DemoWorkspaceOwner(Guid WorkspaceId, Guid UserId);

public interface IDemoStore
{
    Task<bool> IsDemoWorkspaceAsync(Guid workspaceId, CancellationToken cancellationToken);

    // Null unless the visitor account is active, a Member of the demo workspace and nothing else.
    Task<DemoSignInAccount?> FindVisitorAsync(CancellationToken cancellationToken);

    Task<DemoWorkspaceOwner?> FindOperatorAsync(CancellationToken cancellationToken);

    Task<int> CountCreatedInvestigationsAsync(Guid workspaceId, DateTimeOffset since, CancellationToken cancellationToken);

    // Runs one at a time across processes, in one transaction that is committed only when commit says so.
    Task<T> ExclusivelyAsync<T>(Func<Task<T>> work, Func<T, bool> commit, CancellationToken cancellationToken);

    Task<int> RemoveInvestigationsAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken);
}
