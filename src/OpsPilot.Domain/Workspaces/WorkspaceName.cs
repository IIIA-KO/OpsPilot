using System.Text;

namespace OpsPilot.Domain.Workspaces;

public static class WorkspaceName
{
    public static Result<string> Create(string? value)
    {
        string name = value?.Trim() ?? string.Empty;

        return name.Length is > 0 and <= WorkspaceLimits.NameMaxLength
            && !name.Any(char.IsControl)
            && name.EnumerateRunes().All(x => x != Rune.ReplacementChar)
                ? name
                : WorkspaceErrors.InvalidName;
    }
}
