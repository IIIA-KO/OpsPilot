using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Workspaces.ChangeMemberRole;

public sealed class ChangeMemberRoleHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IWorkspaceMembers _members;

    public ChangeMemberRoleHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IWorkspaceMembers members
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._members = members;
    }

    public async Task<Result<WorkspaceMember>> HandleAsync(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageMembers, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        return await this._members.ChangeRoleAsync(workspaceId, this._currentUser.UserId, userId, role, cancellationToken);
    }
}
