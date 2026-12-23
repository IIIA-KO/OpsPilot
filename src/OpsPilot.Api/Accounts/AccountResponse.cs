using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Accounts;

internal sealed record AccountResponse(
    Guid Id,
    string Email,
    string DisplayName,
    IReadOnlyList<AccountWorkspaceResponse> Workspaces
)
{
    public static AccountResponse From(AccountProfile profile) =>
        new(
            profile.UserId,
            profile.Email,
            profile.DisplayName,
            [.. profile.Workspaces.Select(x => new AccountWorkspaceResponse(x.WorkspaceId, x.Name, x.Slug, x.Role.ToString()))]
        );
}

internal sealed record AccountWorkspaceResponse(Guid Id, string Name, string Slug, string Role);
