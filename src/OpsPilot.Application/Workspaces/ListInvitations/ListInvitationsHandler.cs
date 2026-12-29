using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.Workspaces.ListInvitations;

public sealed record InvitationList(IReadOnlyList<WorkspaceInvitation> Items);

public sealed class ListInvitationsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IWorkspaceInvitations _invitations;

    public ListInvitationsHandler(
        WorkspaceAuthorization authorization,
        IWorkspaceInvitations invitations
    )
    {
        this._authorization = authorization;
        this._invitations = invitations;
    }

    public async Task<Result<InvitationList>> HandleAsync(
        Guid workspaceId,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageMembers, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        return new InvitationList(await this._invitations.ListAsync(workspaceId, cancellationToken));
    }
}
