using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpsPilot.AI.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.AI.Anthropic;

public sealed class AnthropicProvider : IAIProvider
{
    public const string ProviderName = "Anthropic";

    private const string ApiVersion = "2026-10-21";

    private static readonly Uri DefaultBaseUri = new("https://api.anthropic.com");

    private readonly IAIHttpClient _client;
    private readonly AIProviderOptions _options;
    private readonly Uri _address;
    private readonly Dictionary<string, string> _headers;

    public AnthropicProvider(IAIHttpClient client, AIProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        this._client = client;
        this._options = options;
        this._address = new Uri($"{(options.BaseUri ?? DefaultBaseUri).AbsoluteUri.TrimEnd('/')}/v1/messages");
        this._headers = new Dictionary<string, string>
        {
            ["x-api-key"] = options.ApiKey!,
            ["anthropic-version"] = ApiVersion,
        };
    }

    public string Name => ProviderName;

    public string Model => this._options.Model!;

    public async Task<Result<AICompletion>> CompleteAsync(AIRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        Result<JsonDocument> result = await this._client.PostJsonAsync(
            this._address,
            this._headers,
            this.Body(request),
            cancellationToken
        );
        if (result is not JsonDocument document)
        {
            return result is Error error ? error : AIProviderErrors.InvalidResponse;
        }

        using (document)
        {
            return Read(document.RootElement) is { } completion ? completion : AIProviderErrors.InvalidResponse;
        }
    }

    private string Body(AIRequest request)
    {
        JsonArray messages = [];
        foreach (AIMessage message in request.Messages)
        {
            messages.Add(new JsonObject
            {
                ["role"] = message.Role == AIRole.User ? "user" : "assistant",
                ["content"] = message.Text,
            });
        }

        JsonNode schema = JsonNode.Parse(request.ResponseSchema)!;
        RemoveUnsupportedLimits(schema);

        return new JsonObject
        {
            ["model"] = this.Model,
            ["max_tokens"] = this._options.MaximumOutputTokens,
            ["system"] = request.Instructions,
            ["messages"] = messages,
            ["output_config"] = new JsonObject
            {
                ["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = schema },
            },
        }.ToJsonString();
    }

    // The API answers with an error to maxItems and to a minItems above 1. The application checks the full schema itself.
    private static void RemoveUnsupportedLimits(JsonNode? node)
    {
        if (node is JsonArray array)
        {
            foreach (JsonNode? item in array)
            {
                RemoveUnsupportedLimits(item);
            }
        }

        if (node is JsonObject schema)
        {
            schema.Remove("maxItems");
            if (schema["minItems"] is JsonValue minimum && minimum.GetValue<int>() > 1)
            {
                schema["minItems"] = 1;
            }

            foreach ((_, JsonNode? value) in schema)
            {
                RemoveUnsupportedLimits(value);
            }
        }
    }

    private static AICompletion? Read(JsonElement root)
    {
        if (root is not { ValueKind: JsonValueKind.Object }
            || !root.TryGetProperty("content", out JsonElement content)
            || content.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var text = new StringBuilder();
        foreach (JsonElement block in content.EnumerateArray())
        {
            if (block.ValueKind == JsonValueKind.Object && Text(block, "type") == "text")
            {
                text.Append(Text(block, "text"));
            }
        }

        AIFinishReason reason = Text(root, "stop_reason") switch
        {
            "max_tokens" or "model_context_window_exceeded" => AIFinishReason.Truncated,
            "refusal" => AIFinishReason.Refused,
            _ => AIFinishReason.Completed,
        };
        root.TryGetProperty("usage", out JsonElement usage);

        return new AICompletion(text.ToString(), reason, Number(usage, "input_tokens"), Number(usage, "output_tokens"));
    }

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
