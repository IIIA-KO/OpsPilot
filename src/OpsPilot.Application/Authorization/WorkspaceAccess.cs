using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Authorization;

public sealed class WorkspaceAccess
{
    private readonly IWorkspaceMembershipReader _membershipReader;

    public WorkspaceAccess(IWorkspaceMembershipReader membershipReader)
    {
        this._membershipReader = membershipReader;
    }

    public async Task<Result> AuthorizeAsync(
        Guid userId,
        Guid workspaceId,
        WorkspacePermission permission,
        CancellationToken cancellationToken
    )
    {
        WorkspaceRole? role = await this._membershipReader.GetRoleAsync(workspaceId, userId, cancellationToken);

        if (role is not { } memberRole)
        {
            return WorkspaceErrors.NotFound;
        }

        return Grants(memberRole, permission) ? new Success() : WorkspaceErrors.AccessDenied;
    }

    private static bool Grants(WorkspaceRole role, WorkspacePermission permission) =>
        permission switch
        {
            WorkspacePermission.ViewWorkspace
                or WorkspacePermission.ViewInvestigations
                or WorkspacePermission.ViewIntegrations => true,
            WorkspacePermission.CreateInvestigations
                or WorkspacePermission.CancelInvestigations
                or WorkspacePermission.EditRcaDocuments =>
                role is WorkspaceRole.Owner or WorkspaceRole.Admin or WorkspaceRole.Member,
            WorkspacePermission.CancelAnyInvestigation
                or WorkspacePermission.ManageIntegrations
                or WorkspacePermission.ManageAISettings
                or WorkspacePermission.EditAnyRcaDocument
                or WorkspacePermission.ApproveRcaDocuments
                or WorkspacePermission.ManageWorkspace
                or WorkspacePermission.ViewAuditEvents =>
                role is WorkspaceRole.Owner or WorkspaceRole.Admin,
            WorkspacePermission.ManageMembers => WorkspaceRoles.ManagesMembers(role),
            _ => false,
        };
}
