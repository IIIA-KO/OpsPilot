using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Api.Authentication;

internal sealed class DevelopmentAuthenticationOptions
{
    public const string SectionName = "Authentication:Development";

    public bool Enabled { get; init; }

    public IReadOnlyList<DevelopmentUser> Users { get; init; } = [];

    public bool HasValidRoles =>
        this.Users.SelectMany(user => user.Workspaces).All(membership => membership.Role is { } role && Enum.IsDefined(role));
}

internal sealed class DevelopmentUser
{
    public Guid Id { get; init; }

    public IReadOnlyList<DevelopmentMembership> Workspaces { get; init; } = [];
}

internal sealed class DevelopmentMembership
{
    public Guid WorkspaceId { get; init; }

    public WorkspaceRole? Role { get; init; }
}
