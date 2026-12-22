namespace OpsPilot.Domain.Workspaces;

public static class WorkspaceErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Workspaces.NotFound", "The workspace does not exist.");

    public static readonly Error AccessDenied =
        Error.Forbidden("Workspaces.AccessDenied", "You do not have permission to perform this action.");
}
