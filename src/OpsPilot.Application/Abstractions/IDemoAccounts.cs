using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

public interface IDemoAccounts
{
    // Needs the transaction of IDemoStore.ExclusivelyAsync, so that a half-made demo is never kept.
    Task<Result<DemoWorkspaceOwner>> EnsureAsync(CancellationToken cancellationToken);
}
