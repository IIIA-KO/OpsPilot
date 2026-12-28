using System.Reflection;

namespace OpsPilot.AI.Abstractions;

public static class AnalysisPrompt
{
    public const string Version = "investigation-analysis.v1";

    public static string Instructions { get; } = Read($"{Version}.md");

    public static string ResponseSchema { get; } = Read($"{Version}.schema.json");

    private static string Read(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The prompt file {name} is missing.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
