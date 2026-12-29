using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.Workspaces.RevokeInvitation;

public sealed class RevokeInvitationHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IWorkspaceInvitations _invitations;

    public RevokeInvitationHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IWorkspaceInvitations invitations
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._invitations = invitations;
    }

    public async Task<Result> HandleAsync(
        Guid workspaceId,
        Guid invitationId,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageMembers, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        return await this._invitations.RevokeAsync(workspaceId, this._currentUser.UserId, invitationId, cancellationToken);
    }
}
