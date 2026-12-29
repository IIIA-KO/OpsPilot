namespace OpsPilot.Domain.Workspaces;

public static class WorkspaceErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Workspaces.NotFound", "The workspace does not exist.");

    public static readonly Error AccessDenied =
        Error.Forbidden("Workspaces.AccessDenied", "You do not have permission to perform this action.");

    public static readonly Error InvalidName =
        Error.Validation("Workspaces.InvalidName", "The workspace name is empty or too long.");

    public static readonly Error InvalidSlug = Error.Validation(
        "Workspaces.InvalidSlug",
        "The slug must be at most 100 characters of a-z, 0-9 and single hyphens between them. Give one explicitly if the name has no such characters."
    );

    public static readonly Error OwnerRequired =
        Error.Forbidden("Workspaces.OwnerRequired", "Only an Owner can change an Owner or make somebody one.");

    public static readonly Error InvalidRole =
        Error.Validation("Workspaces.InvalidRole", "The role must be Owner, Admin, Member or Viewer.");

    public static readonly Error AlreadyMember =
        Error.Conflict("Workspaces.AlreadyMember", "The account is already a member of the workspace.");

    public static readonly Error MemberNotFound =
        Error.NotFound("Workspaces.MemberNotFound", "The account is not a member of the workspace.");

    public static readonly Error SlugTaken =
        Error.Conflict("Workspaces.SlugTaken", "A workspace with this slug already exists.");
}
