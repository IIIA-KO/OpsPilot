using System.Text.Json;
using System.Text.RegularExpressions;
using OpsPilot.AI.Abstractions;
using OpsPilot.AI.Anthropic;
using OpsPilot.AI.OpenAICompatible;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.AI.Tests;

public sealed class ProviderAdapterTests
{
    private static readonly AIRequest Request = new(
        "the instructions",
        [new(AIRole.User, "the evidence"), new(AIRole.Assistant, "first answer"), new(AIRole.User, "correct it")],
        AnalysisPrompt.ResponseSchema
    );

    private readonly FakeHttpClient _client = new();

    [Fact]
    public async Task OpenAICompatible_ShouldSendMessagesSchemaAndKey()
    {
        this._client.Answer = """{"choices":[{"finish_reason":"stop","message":{"content":"{}"}}],"usage":{"prompt_tokens":12,"completion_tokens":3,"completion_tokens_details":{"reasoning_tokens":2}}}""";

        AICompletion completion = await this.CompleteAsync(this.OpenAICompatible("https://ai.example.com/v1/", "test-key"));

        Assert.Equal(new AICompletion("{}", AIFinishReason.Completed, 12, 3, 2), completion);
        Assert.Equal("https://ai.example.com/v1/chat/completions", this._client.Address?.AbsoluteUri);
        Assert.Equal("Bearer test-key", this._client.Headers["Authorization"]);
        JsonElement body = this._client.Body;
        Assert.Equal("test-model", body.GetProperty("model").GetString());
        Assert.Equal(16_000, body.GetProperty("max_completion_tokens").GetInt32());
        Assert.Equal(
            ["system:the instructions", "user:the evidence", "assistant:first answer", "user:correct it"],
            Messages(body)
        );
        JsonElement format = body.GetProperty("response_format").GetProperty("json_schema");
        Assert.True(format.GetProperty("strict").GetBoolean());
        string expected = Regex.Replace(AnalysisPrompt.ResponseSchema, """,\s*"maxItems":\s*\d+|"maxItems":\s*\d+,\s*""", "");
        Assert.DoesNotContain("maxItems", expected, StringComparison.Ordinal);
        Assert.True(JsonElement.DeepEquals(JsonElement.Parse(expected), format.GetProperty("schema")));
    }

    [Fact]
    public async Task OpenAICompatible_ShouldSendNoAuthorization_WhenThereIsNoKey()
    {
        this._client.Answer = """{"choices":[{"message":{"content":"{}"}}]}""";

        AICompletion completion = await this.CompleteAsync(this.OpenAICompatible("http://ollama:11434/v1", null));

        Assert.Empty(this._client.Headers);
        Assert.Null(completion.InputTokens);
        Assert.Null(completion.OutputTokens);
    }

    [Theory]
    [InlineData("""{"finish_reason":"length","message":{"content":"{"}}""", AIFinishReason.Truncated)]
    [InlineData("""{"finish_reason":"content_filter","message":{"content":null}}""", AIFinishReason.Refused)]
    [InlineData("""{"finish_reason":"stop","message":{"content":null,"refusal":"no"}}""", AIFinishReason.Refused)]
    [InlineData("""{"finish_reason":"stop","message":{"content":"{}","refusal":null}}""", AIFinishReason.Completed)]
    public async Task OpenAICompatible_ShouldReadFinishReason(string choice, AIFinishReason expected)
    {
        this._client.Answer = $$"""{"choices":[{{choice}}]}""";

        Assert.Equal(expected, (await this.CompleteAsync(this.OpenAICompatible("https://ai.example.com", null))).FinishReason);
    }

    [Fact]
    public async Task Anthropic_ShouldSendMessagesSchemaAndVersion()
    {
        this._client.Answer = """{"content":[{"type":"thinking","thinking":"x"},{"type":"text","text":"{"},{"type":"text","text":"}"}],"stop_reason":"end_turn","usage":{"input_tokens":12,"output_tokens":3,"output_tokens_details":{"thinking_tokens":2}}}""";

        AICompletion completion = await this.CompleteAsync(this.Anthropic());

        Assert.Equal(new AICompletion("{}", AIFinishReason.Completed, 12, 3, 2), completion);
        Assert.Equal("https://api.anthropic.com/v1/messages", this._client.Address?.AbsoluteUri);
        Assert.Equal("test-key", this._client.Headers["x-api-key"]);
        Assert.Equal("2026-10-21", this._client.Headers["anthropic-version"]);
        Assert.Equal("the instructions", this._client.Body.GetProperty("system").GetString());
        Assert.Equal(["user:the evidence", "assistant:first answer", "user:correct it"], Messages(this._client.Body));
    }

    [Fact]
    public async Task Anthropic_ShouldSendSmallerSchema()
    {
        this._client.Answer = """{"content":[],"stop_reason":"end_turn"}""";

        await this.CompleteAsync(this.Anthropic());

        JsonElement format = this._client.Body.GetProperty("output_config").GetProperty("format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        JsonElement schema = format.GetProperty("schema");
        Assert.True(JsonElement.DeepEquals(
            JsonElement.Parse(AnalysisPrompt.ResponseSchema).GetProperty("required"),
            schema.GetProperty("required")
        ));
        Assert.All(
            ["minLength", "maxLength", "minItems", "maxItems", "pattern", "format"],
            x => Assert.DoesNotContain($"\"{x}\":", schema.GetRawText(), StringComparison.Ordinal)
        );

        JsonElement finding = Items(schema, "findings");
        Assert.False(finding.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(
            ["Low", "Medium", "High"],
            Shared(schema, finding, "importance").GetProperty("enum").EnumerateArray().Select(x => x.GetString())
        );
        Assert.Equal("string", Shared(schema, finding, "evidenceIds").GetProperty("items").GetProperty("type").GetString());
        Assert.Equal(4, Shared(schema, Items(schema, "recommendedActions"), "type").GetProperty("enum").GetArrayLength());
    }

    [Theory]
    [InlineData("max_tokens", AIFinishReason.Truncated)]
    [InlineData("model_context_window_exceeded", AIFinishReason.Truncated)]
    [InlineData("refusal", AIFinishReason.Refused)]
    [InlineData("schema_enforcement_failed", AIFinishReason.Completed)]
    public async Task Anthropic_ShouldReadStopReason(string reason, AIFinishReason expected)
    {
        this._client.Answer = $$"""{"content":[],"stop_reason":"{{reason}}"}""";

        Assert.Equal(expected, (await this.CompleteAsync(this.Anthropic())).FinishReason);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"choices":[],"content":"text"}""")]
    [InlineData("""{"choices":[{"message":null}],"content":null}""")]
    [InlineData("""{"choices":[{"message":{"content":"\ud800"}}],"content":[{"type":"text","text":"\ud800"}]}""")]
    public async Task Providers_ShouldRejectUnexpectedResponse(string answer)
    {
        this._client.Answer = answer;

        foreach (IAIProvider provider in this.Providers())
        {
            Assert.Equal(AIProviderErrors.InvalidResponse, (await provider.CompleteAsync(Request, TestContext.Current.CancellationToken)).Value);
        }
    }

    [Fact]
    public async Task Providers_ShouldPassOnErrorOfTheHttpClient()
    {
        this._client.Failure = AIProviderErrors.RateLimited;

        foreach (IAIProvider provider in this.Providers())
        {
            Assert.Equal(AIProviderErrors.RateLimited, (await provider.CompleteAsync(Request, TestContext.Current.CancellationToken)).Value);
        }
    }

    private IAIProvider[] Providers() => [this.OpenAICompatible("https://ai.example.com", null), this.Anthropic()];

    private OpenAICompatibleProvider OpenAICompatible(string baseUrl, string? key) =>
        new(this._client, Settings(AIProviderKind.OpenAICompatible, baseUrl, key));

    private AnthropicProvider Anthropic() =>
        new(this._client, Settings(AIProviderKind.Anthropic, AIProviderSettings.AnthropicBaseUrl, "test-key"));

    private static AIProviderSettings Settings(AIProviderKind kind, string baseUrl, string? key) =>
        new()
        {
            Kind = kind,
            BaseUri = new Uri(baseUrl),
            Model = "test-model",
            ApiKey = key,
            Timeout = TimeSpan.FromSeconds(30),
            MaximumOutputTokens = 16_000,
        };

    private async Task<AICompletion> CompleteAsync(IAIProvider provider)
    {
        Result<AICompletion> result = await provider.CompleteAsync(Request, TestContext.Current.CancellationToken);

        return Assert.IsType<AICompletion>(result.Value);
    }

    private static JsonElement Items(JsonElement schema, string property) =>
        schema.GetProperty("properties").GetProperty(property).GetProperty("items");

    private static JsonElement Shared(JsonElement schema, JsonElement owner, string property)
    {
        string reference = owner.GetProperty("properties").GetProperty(property).GetProperty("$ref").GetString()!;

        return schema.GetProperty("$defs").GetProperty(reference["#/$defs/".Length..]);
    }

    private static string[] Messages(JsonElement body) =>
    [
        .. body.GetProperty("messages").EnumerateArray()
            .Select(x => $"{x.GetProperty("role").GetString()}:{x.GetProperty("content").GetString()}"),
    ];
}
