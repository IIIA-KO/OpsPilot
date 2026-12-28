using System.Text.Json;
using System.Text.Json.Nodes;

namespace OpsPilot.AI.Anthropic;

// The API refuses the full schema as too large, even without the limits, unless repeated parts are shared.
// The application checks answers against the full schema itself.
internal sealed class AnthropicSchema
{
    private readonly JsonObject _shared = [];
    private readonly Dictionary<string, string> _names = [];

    private AnthropicSchema()
    {
    }

    public static JsonNode From(string schema)
    {
        using var document = JsonDocument.Parse(schema);
        var converter = new AnthropicSchema();
        JsonObject result = converter.Convert(document.RootElement);
        result["$defs"] = converter._shared;

        return result;
    }

    private JsonObject Convert(JsonElement schema)
    {
        JsonObject result = [];
        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            switch (keyword.Name)
            {
                case "type" or "required" or "additionalProperties" or "enum":
                    result[keyword.Name] = JsonNode.Parse(keyword.Value.GetRawText());
                    break;
                case "items":
                    result[keyword.Name] = this.Convert(keyword.Value);
                    break;
                case "properties":
                    JsonObject properties = [];
                    foreach (JsonProperty property in keyword.Value.EnumerateObject())
                    {
                        properties[property.Name] = this.Convert(property.Value);
                    }

                    result[keyword.Name] = properties;
                    break;
            }
        }

        return result.ContainsKey("enum") || IsListOfText(result) ? this.Share(result) : result;
    }

    private static bool IsListOfText(JsonObject schema) =>
        schema["items"] is JsonObject items && items["type"] is JsonValue type && type.GetValue<string>() == "string";

    private JsonObject Share(JsonObject schema)
    {
        string text = schema.ToJsonString();
        if (!this._names.TryGetValue(text, out string? name))
        {
            name = $"d{this._names.Count}";
            this._names[text] = name;
            this._shared[name] = schema;
        }

        return new JsonObject { ["$ref"] = $"#/$defs/{name}" };
    }
}
