using System.Globalization;
using System.Text;

namespace OpsPilot.Domain.Workspaces;

public static class WorkspaceSlug
{
    public const int MaximumLength = 100;

    public static bool IsValid(string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);

        return slug.Length is > 0 and <= MaximumLength
            && slug[0] != '-'
            && slug[^1] != '-'
            && !slug.Contains("--", StringComparison.Ordinal)
            && slug.All(x => char.IsAsciiLetterLower(x) || char.IsAsciiDigit(x) || x == '-');
    }

    public static string FromName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var slug = new StringBuilder();
        foreach (char character in name.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                slug.Append(char.ToLowerInvariant(character));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark
                && slug.Length > 0
                && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        return slug.ToString(0, Math.Min(slug.Length, MaximumLength)).TrimEnd('-');
    }
}
