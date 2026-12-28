using OpsPilot.Domain.AIProviders;

namespace OpsPilot.AI.Abstractions;

// A class, because a record would print the key in ToString.
public sealed class AIProviderSettings
{
    public const string AnthropicBaseUrl = "https://api.anthropic.com";

    public required AIProviderKind Kind { get; init; }

    public required Uri BaseUri { get; init; }

    public required string Model { get; init; }

    public string? ApiKey { get; init; }

    public required TimeSpan Timeout { get; init; }

    public required int MaximumOutputTokens { get; init; }
}
