using OpsPilot.Api.Accounts;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Api.Workspaces;

internal static class WorkspaceRequests
{
    private const int CodeMaxLength = 100;

    // By name only: Enum.TryParse would accept a number as well.
    public static WorkspaceRole? Role(string? value) =>
        Enum.GetValues<WorkspaceRole>()
            .Select(x => (WorkspaceRole?)x)
            .FirstOrDefault(x => string.Equals(x.ToString(), value, StringComparison.OrdinalIgnoreCase));

    public static string Code(string? value) => AccountRequests.Present(value, CodeMaxLength) ?? string.Empty;
}
