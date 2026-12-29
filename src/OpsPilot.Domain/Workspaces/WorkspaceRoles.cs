namespace OpsPilot.Domain.Workspaces;

public static class WorkspaceRoles
{
    public static bool ManagesMembers(WorkspaceRole role) => role is WorkspaceRole.Owner or WorkspaceRole.Admin;

    // Asked for the role that a person has and for the one they would get.
    public static bool CanManage(WorkspaceRole actor, WorkspaceRole role) =>
        actor switch
        {
            WorkspaceRole.Owner => true,
            WorkspaceRole.Admin => role != WorkspaceRole.Owner,
            _ => false,
        };
}
