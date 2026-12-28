using System.Text.Json;
using OpsPilot.AI.Abstractions;
using OpsPilot.AI.Anthropic;
using OpsPilot.AI.OpenAICompatible;
using OpsPilot.Domain;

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
        this._client.Answer = """{"choices":[{"finish_reason":"stop","message":{"content":"{}"}}],"usage":{"prompt_tokens":12,"completion_tokens":3}}""";

        AICompletion completion = await this.CompleteAsync(this.OpenAICompatible("https://ai.example.com/v1/", "test-key"));

        Assert.Equal(new AICompletion("{}", AIFinishReason.Completed, 12, 3), completion);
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
        Assert.True(JsonElement.DeepEquals(JsonElement.Parse(AnalysisPrompt.ResponseSchema), format.GetProperty("schema")));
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
        this._client.Answer = """{"content":[{"type":"thinking","thinking":"x"},{"type":"text","text":"{"},{"type":"text","text":"}"}],"stop_reason":"end_turn","usage":{"input_tokens":12,"output_tokens":3}}""";

        AICompletion completion = await this.CompleteAsync(this.Anthropic());

        Assert.Equal(new AICompletion("{}", AIFinishReason.Completed, 12, 3), completion);
        Assert.Equal("https://api.anthropic.com/v1/messages", this._client.Address?.AbsoluteUri);
        Assert.Equal("test-key", this._client.Headers["x-api-key"]);
        Assert.Equal("2026-10-21", this._client.Headers["anthropic-version"]);
        Assert.Equal("the instructions", this._client.Body.GetProperty("system").GetString());
        Assert.Equal(["user:the evidence", "assistant:first answer", "user:correct it"], Messages(this._client.Body));
    }

    [Fact]
    public async Task Anthropic_ShouldRemoveLimitsThatTheApiRejects()
    {
        this._client.Answer = """{"content":[],"stop_reason":"end_turn"}""";

        await this.CompleteAsync(this.Anthropic());

        JsonElement format = this._client.Body.GetProperty("output_config").GetProperty("format");
        string schema = format.GetProperty("schema").GetRawText();
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.DoesNotContain("maxItems", schema, StringComparison.Ordinal);
        Assert.DoesNotContain("\"minItems\":2", schema, StringComparison.Ordinal);
        Assert.Contains("\"minItems\":1", schema, StringComparison.Ordinal);
        Assert.Contains("\"minItems\": 2", AnalysisPrompt.ResponseSchema, StringComparison.Ordinal);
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
        new(this._client, new AIProviderOptions { Model = "test-model", BaseUrl = baseUrl, ApiKey = key });

    private AnthropicProvider Anthropic() =>
        new(this._client, new AIProviderOptions { Model = "test-model", ApiKey = "test-key" });

    private async Task<AICompletion> CompleteAsync(IAIProvider provider)
    {
        Result<AICompletion> result = await provider.CompleteAsync(Request, TestContext.Current.CancellationToken);

        return Assert.IsType<AICompletion>(result.Value);
    }

    private static string[] Messages(JsonElement body) =>
    [
        .. body.GetProperty("messages").EnumerateArray()
            .Select(x => $"{x.GetProperty("role").GetString()}:{x.GetProperty("content").GetString()}"),
    ];
}
