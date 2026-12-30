using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Accounts;

internal sealed record AccountResponse(
    Guid Id,
    string Email,
    string DisplayName,
    IReadOnlyList<AccountWorkspaceResponse> Workspaces,
    bool Demo
)
{
    public static AccountResponse From(AccountProfile profile, bool demo) =>
        new(
            profile.UserId,
            profile.Email,
            profile.DisplayName,
            [.. profile.Workspaces.Select(x => new AccountWorkspaceResponse(x.WorkspaceId, x.Name, x.Slug, x.Role.ToString()))],
            demo
        );
}

internal sealed record AccountWorkspaceResponse(Guid Id, string Name, string Slug, string Role);
