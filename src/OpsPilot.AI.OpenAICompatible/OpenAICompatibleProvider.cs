using System.Text.Json;
using System.Text.Json.Nodes;
using OpsPilot.AI.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.AI.OpenAICompatible;

public sealed class OpenAICompatibleProvider : IAIProvider
{
    public const string ProviderName = "OpenAICompatible";

    private readonly IAIHttpClient _client;
    private readonly AIProviderSettings _settings;
    private readonly Uri _address;
    private readonly Dictionary<string, string> _headers = [];

    public OpenAICompatibleProvider(IAIHttpClient client, AIProviderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        this._client = client;
        this._settings = settings;
        this._address = new Uri($"{settings.BaseUri.AbsoluteUri.TrimEnd('/')}/chat/completions");
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            this._headers["Authorization"] = $"Bearer {settings.ApiKey}";
        }
    }

    public string Name => ProviderName;

    public string Model => this._settings.Model;

    public async Task<Result<AICompletion>> CompleteAsync(AIRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        Result<JsonDocument> result = await this._client.PostJsonAsync(
            this._address,
            this._headers,
            this.Body(request),
            this._settings.Timeout,
            cancellationToken
        );
        if (result is not JsonDocument document)
        {
            return result is Error error ? error : AIProviderErrors.InvalidResponse;
        }

        using (document)
        {
            try
            {
                return Read(document.RootElement) is { } completion ? completion : AIProviderErrors.InvalidResponse;
            }
            // Half of a surrogate pair cannot be read as text.
            catch (InvalidOperationException)
            {
                return AIProviderErrors.InvalidResponse;
            }
        }
    }

    private string Body(AIRequest request)
    {
        JsonArray messages = [Message("system", request.Instructions)];
        foreach (AIMessage message in request.Messages)
        {
            messages.Add(Message(message.Role == AIRole.User ? "user" : "assistant", message.Text));
        }

        JsonNode schema = JsonNode.Parse(request.ResponseSchema)!;
        RemoveListMaximums(schema);

        return new JsonObject
        {
            ["model"] = this.Model,
            ["messages"] = messages,
            // Reasoning models reject the older max_tokens.
            ["max_completion_tokens"] = this._settings.MaximumOutputTokens,
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject
                {
                    ["name"] = "investigation_analysis",
                    ["strict"] = true,
                    ["schema"] = schema,
                },
            },
        }.ToJsonString();
    }

    // Gemini refuses the schema with them as too complex. The application checks answers against the full schema itself.
    private static void RemoveListMaximums(JsonNode? node)
    {
        if (node is JsonObject schema)
        {
            schema.Remove("maxItems");
            foreach ((_, JsonNode? value) in schema)
            {
                RemoveListMaximums(value);
            }
        }
    }

    private static JsonObject Message(string role, string content) =>
        new JsonObject { ["role"] = role, ["content"] = content };

    private static AICompletion? Read(JsonElement root)
    {
        if (root is not { ValueKind: JsonValueKind.Object }
            || !root.TryGetProperty("choices", out JsonElement choices)
            || choices is not { ValueKind: JsonValueKind.Array }
            || choices.GetArrayLength() == 0
            || choices[0] is not { ValueKind: JsonValueKind.Object } choice
            || !choice.TryGetProperty("message", out JsonElement message)
            || message.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? finish = Text(choice, "finish_reason");
        AIFinishReason reason = finish switch
        {
            "length" => AIFinishReason.Truncated,
            "content_filter" => AIFinishReason.Refused,
            _ => string.IsNullOrEmpty(Text(message, "refusal")) ? AIFinishReason.Completed : AIFinishReason.Refused,
        };
        root.TryGetProperty("usage", out JsonElement usage);

        return new AICompletion(
            Text(message, "content") ?? string.Empty,
            reason,
            Number(usage, "prompt_tokens"),
            Number(usage, "completion_tokens"),
            Number(Details(usage), "reasoning_tokens")
        );
    }

    private static JsonElement Details(JsonElement usage) =>
        usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty("completion_tokens_details", out JsonElement details)
            ? details
            : default;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out JsonElement value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out int number)
            ? number
            : null;
}
