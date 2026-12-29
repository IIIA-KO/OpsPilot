using System.Reflection;
using System.Text.Json.Nodes;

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

    // Indentation would take room from the evidence in the smallest input.
    public static string ReadSchema(string name) => JsonNode.Parse(Read(name))!.ToJsonString();
}
