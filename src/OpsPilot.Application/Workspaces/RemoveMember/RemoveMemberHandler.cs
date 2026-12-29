using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.Workspaces.RemoveMember;

public sealed class RemoveMemberHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IWorkspaceMembers _members;

    public RemoveMemberHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IWorkspaceMembers members
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._members = members;
    }

    public async Task<Result> HandleAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageMembers, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        return await this._members.RemoveAsync(workspaceId, this._currentUser.UserId, userId, cancellationToken);
    }
}
