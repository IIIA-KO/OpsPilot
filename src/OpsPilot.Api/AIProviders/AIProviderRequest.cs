using OpsPilot.Application.AIProviders;

namespace OpsPilot.Api.AIProviders;

// A class, because a record would print the key in ToString.
internal class AIProviderRequest
{
    public string? Name { get; init; }

    public string? BaseUrl { get; init; }

    public string? Model { get; init; }

    public string? ApiKey { get; init; }

    public int? TimeoutSeconds { get; init; }

    public int? MaximumInputTokens { get; init; }

    public int? MaximumOutputTokens { get; init; }

    public AIProviderInput ToInput() =>
        new()
        {
            Name = this.Name,
            BaseUrl = this.BaseUrl,
            Model = this.Model,
            ApiKey = this.ApiKey,
            TimeoutSeconds = this.TimeoutSeconds,
            MaximumInputTokens = this.MaximumInputTokens,
            MaximumOutputTokens = this.MaximumOutputTokens,
        };
}
