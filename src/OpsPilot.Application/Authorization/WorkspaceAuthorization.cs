using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Application.Authorization;

public sealed class WorkspaceAuthorization
{
    private readonly ICurrentUser _currentUser;
    private readonly WorkspaceAccess _access;

    public WorkspaceAuthorization(ICurrentUser currentUser, IWorkspaceMembershipReader membershipReader)
    {
        this._currentUser = currentUser;
        this._access = new WorkspaceAccess(membershipReader);
    }

    public Task<Result> AuthorizeAsync(
        Guid workspaceId,
        WorkspacePermission permission,
        CancellationToken cancellationToken
    )
    {
        return this._access.AuthorizeAsync(this._currentUser.UserId, workspaceId, permission, cancellationToken);
    }
}
