namespace OpsPilot.Application.AIProviders;

// A class, because a record would print the key in ToString.
public sealed class AIProviderInput
{
    public string? Name { get; init; }

    public string? BaseUrl { get; init; }

    public string? Model { get; init; }

    public string? ApiKey { get; init; }

    public int? TimeoutSeconds { get; init; }

    public int? MaximumInputTokens { get; init; }

    public int? MaximumOutputTokens { get; init; }
}
