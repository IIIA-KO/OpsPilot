namespace OpsPilot.AI.Abstractions;

public static class EvidenceRequestPrompt
{
    public const string Version = "evidence-requests.v2";

    public static string Instructions { get; } = PromptFiles.Read($"{Version}.md");

    public static string ResponseSchema { get; } = PromptFiles.ReadSchema($"{Version}.schema.json");
}
