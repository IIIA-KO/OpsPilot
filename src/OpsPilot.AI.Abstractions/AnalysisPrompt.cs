namespace OpsPilot.AI.Abstractions;

public static class AnalysisPrompt
{
    public const string Version = "investigation-analysis.v2";

    public static string Instructions { get; } = PromptFiles.Read($"{Version}.md");

    public static string ResponseSchema { get; } = PromptFiles.Read($"{Version}.schema.json");
}
