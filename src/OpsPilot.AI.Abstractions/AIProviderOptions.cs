namespace OpsPilot.AI.Abstractions;

public sealed class AIProviderOptions
{
    public const string SectionName = "AiProvider";

    public string? Provider { get; init; }

    public string? Model { get; init; }

    public string? BaseUrl { get; init; }

    public string? ApiKey { get; init; }

    public int TimeoutSeconds { get; init; } = 240;

    public int MaximumInputTokens { get; init; } = 32_000;

    public int MaximumOutputTokens { get; init; } = 16_000;

    public int MaximumConcurrentRequests { get; init; } = 3;

    public int MaximumResponseBytes { get; init; } = 2_097_152;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(this.Provider);

    // Something is set, but not the provider: the operator meant to use AI and would otherwise not notice the mistake.
    public bool IsIncomplete =>
        !this.IsConfigured
        && !(string.IsNullOrWhiteSpace(this.Model)
            && string.IsNullOrWhiteSpace(this.BaseUrl)
            && string.IsNullOrWhiteSpace(this.ApiKey));

    public bool HasValidLimits =>
        this is
        {
            TimeoutSeconds: >= 1 and <= 3600,
            MaximumInputTokens: >= 12_000 and <= 1_000_000,
            MaximumOutputTokens: >= 1_000 and <= 200_000,
            MaximumConcurrentRequests: >= 1 and <= 100,
            MaximumResponseBytes: >= 65_536 and <= 104_857_600,
        };

    // The key becomes a header value.
    public bool HasValidApiKey => string.IsNullOrWhiteSpace(this.ApiKey) || this.ApiKey.All(x => x is > ' ' and < '\x7f');

    public Uri? BaseUri =>
        Uri.TryCreate(this.BaseUrl, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && uri.UserInfo.Length == 0
        && uri.Query.Length == 0
        && uri.Fragment.Length == 0
            ? uri
            : null;
}
