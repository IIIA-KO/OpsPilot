using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders;

public sealed record ValidAIProvider(HttpEndpoint Endpoint, AIProviderLimits Limits);

public sealed class AIProviderValidator
{
    private const int DefaultTimeoutSeconds = 240;
    private const int DefaultInputTokens = 32_000;
    private const int DefaultOutputTokens = 16_000;
    // Claude thinks before it answers, and its thinking counts as output.
    private const int DefaultAnthropicOutputTokens = 32_000;

    private readonly IAIEndpointPolicy _policy;
    private readonly AILimits _limits;

    public AIProviderValidator(IAIEndpointPolicy policy, AILimits limits)
    {
        this._policy = policy;
        this._limits = limits;
    }

    public Result<ValidAIProvider> Validate(AIProviderKind kind, AIProviderInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        List<Error> errors = [];
        if (AIProviderConnection.ValidateName(input.Name) is Error nameError)
        {
            errors.Add(nameError);
        }

        if (AIProviderConnection.ValidateModel(input.Model) is Error modelError)
        {
            errors.Add(modelError);
        }

        if (input.ApiKey is { } apiKey && !IsApiKey(apiKey))
        {
            errors.Add(AIProviderConnectionErrors.InvalidApiKey);
        }

        AIProviderLimits maximum = this._limits.PerProvider;
        AIProviderLimits defaults = AIProviderLimits.Of(
            DefaultTimeoutSeconds,
            DefaultInputTokens,
            kind == AIProviderKind.Anthropic ? DefaultAnthropicOutputTokens : DefaultOutputTokens
        ).CappedAt(maximum);
        Result<AIProviderLimits> limits = AIProviderLimits.Of(
            input.TimeoutSeconds ?? defaults.TimeoutSeconds,
            input.MaximumInputTokens ?? defaults.MaximumInputTokens,
            input.MaximumOutputTokens ?? defaults.MaximumOutputTokens
        ).CheckedAgainst(maximum);
        if (limits is Error limitsError)
        {
            errors.AddRange(limitsError is ValidationError several ? several.Errors : [limitsError]);
        }

        string? baseUrl = kind == AIProviderKind.Anthropic && string.IsNullOrWhiteSpace(input.BaseUrl)
            ? AIProviderSettings.AnthropicBaseUrl
            : input.BaseUrl;
        Result<HttpEndpoint> endpoint = HttpEndpoint.Create(baseUrl, AIProviderConnectionErrors.InvalidBaseUrl);
        if (endpoint is Error endpointError)
        {
            errors.Add(endpointError);
        }
        else if (endpoint is HttpEndpoint valid && !this._policy.AllowsConfiguration(valid))
        {
            errors.Add(AIProviderConnectionErrors.EndpointNotAllowed);
        }

        return errors.Count == 0
            && endpoint is HttpEndpoint validEndpoint
            && limits is AIProviderLimits validLimits
                ? new ValidAIProvider(validEndpoint, validLimits)
                : new ValidationError([.. errors]);
    }

    // The key becomes a header value.
    private static bool IsApiKey(string value) =>
        value.Length is > 0 and <= AIProviderConnection.ApiKeyMaxLength && value.All(x => x is > ' ' and <= '~');
}
