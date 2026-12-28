using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.ListAIProviders;
using OpsPilot.Application.AIProviders.TestAIProvider;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Api.AIProviders;

internal static class AIProviderMapping
{
    public static string ToApi(AIProviderKind kind) =>
        kind switch
        {
            AIProviderKind.OpenAICompatible => "openai-compatible",
            AIProviderKind.Anthropic => "anthropic",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    public static AIProviderKind? FromApi(string? provider) =>
        provider switch
        {
            "openai-compatible" => AIProviderKind.OpenAICompatible,
            "anthropic" => AIProviderKind.Anthropic,
            _ => null,
        };
}

internal sealed record AIProviderSummaryResponse(Guid Id, string Name, string Provider, string Model, bool Consented)
{
    public static AIProviderSummaryResponse From(AIProviderDetails details) =>
        new(
            details.Id,
            details.Name,
            AIProviderMapping.ToApi(details.Kind),
            details.Model,
            details.ConsentedAt is not null
        );
}

internal sealed record AIProviderListResponse(IReadOnlyList<AIProviderSummaryResponse> Items)
{
    public static AIProviderListResponse From(AIProviderList list) =>
        new([.. list.Items.Select(AIProviderSummaryResponse.From)]);
}

internal sealed record AIProviderResponse(
    Guid Id,
    string Name,
    string Provider,
    string Model,
    string BaseUrl,
    int TimeoutSeconds,
    int MaximumInputTokens,
    int MaximumOutputTokens,
    bool ApiKeyConfigured,
    DateTimeOffset? ConsentedAt,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset CreatedAt
)
{
    public static AIProviderResponse From(AIProviderDetails details) =>
        new(
            details.Id,
            details.Name,
            AIProviderMapping.ToApi(details.Kind),
            details.Model,
            details.BaseUrl,
            details.Limits.TimeoutSeconds,
            details.Limits.MaximumInputTokens,
            details.Limits.MaximumOutputTokens,
            details.ApiKeyConfigured,
            details.ConsentedAt,
            details.LastValidatedAt,
            details.CreatedAt
        );
}

internal sealed record AIProviderTestResponse(
    string Status,
    DateTimeOffset TestedAt,
    long DurationMs,
    string? ErrorCode,
    string? Message
)
{
    public static AIProviderTestResponse From(AIProviderTest test) =>
        new(
            test.Failure is null ? "successful" : "failed",
            test.TestedAt,
            (long)test.Duration.TotalMilliseconds,
            test.Failure?.Code,
            test.Failure?.Description
        );
}
