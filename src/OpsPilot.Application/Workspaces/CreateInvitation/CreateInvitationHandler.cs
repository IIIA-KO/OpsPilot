using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Workspaces.CreateInvitation;

public sealed class CreateInvitationHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IWorkspaceInvitations _invitations;

    public CreateInvitationHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IWorkspaceInvitations invitations
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._invitations = invitations;
    }

    public async Task<Result<IssuedInvitation>> HandleAsync(
        Guid workspaceId,
        Guid sessionId,
        string email,
        WorkspaceRole role,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageMembers, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        if (role == WorkspaceRole.Owner)
        {
            return InvitationErrors.OwnerRole;
        }

        return await this._invitations.CreateAsync(
            workspaceId,
            this._currentUser.UserId,
            sessionId,
            email,
            role,
            cancellationToken
        );
    }
}
