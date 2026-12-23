namespace OpsPilot.Worker.Commands;

internal static class CommandOptions
{
    private const string Prefix = "--";

    public static Dictionary<string, string>? Parse(
        IReadOnlyList<string> arguments,
        IReadOnlyCollection<string> required,
        IReadOnlyCollection<string> optional,
        IReadOnlyCollection<string> flags
    )
    {
        Dictionary<string, string> options = [];
        for (int index = 0; index < arguments.Count; index++)
        {
            if (!arguments[index].StartsWith(Prefix, StringComparison.Ordinal))
            {
                return null;
            }

            string[] parts = arguments[index][Prefix.Length..].Split('=', 2);
            string name = parts[0];
            string value;
            if (flags.Contains(name) && parts.Length == 1)
            {
                value = string.Empty;
            }
            else if (!required.Contains(name) && !optional.Contains(name))
            {
                return null;
            }
            else if (parts.Length == 2)
            {
                value = parts[1];
            }
            else if (index + 1 < arguments.Count && !arguments[index + 1].StartsWith(Prefix, StringComparison.Ordinal))
            {
                value = arguments[++index];
            }
            else
            {
                return null;
            }

            if (!options.TryAdd(name, value))
            {
                return null;
            }
        }

        return required.All(options.ContainsKey) ? options : null;
    }
}
