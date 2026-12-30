using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Demo;

public sealed class DemoAccess
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IDemoStore _store;

    public DemoAccess(WorkspaceAuthorization authorization, IDemoStore store)
    {
        this._authorization = authorization;
        this._store = store;
    }

    public async Task<Result> AuthorizeAsync(
        Guid workspaceId,
        WorkspacePermission permission,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, permission, cancellationToken);
        if (access is Error error)
        {
            return error;
        }

        return await this._store.IsDemoWorkspaceAsync(workspaceId, cancellationToken)
            ? new Success()
            : WorkspaceErrors.NotFound;
    }
}
