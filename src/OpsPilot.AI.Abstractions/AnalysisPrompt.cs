namespace OpsPilot.AI.Abstractions;

public static class AnalysisPrompt
{
    public const string Version = "investigation-analysis.v5";

    public static string Instructions { get; } = PromptFiles.Read($"{Version}.md");

    public static string ResponseSchema { get; } = PromptFiles.ReadSchema($"{Version}.schema.json");
}
