using System.Reflection;

namespace OpsPilot.AI.Abstractions;

internal static class PromptFiles
{
    public static string Read(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The prompt file {name} is missing.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
