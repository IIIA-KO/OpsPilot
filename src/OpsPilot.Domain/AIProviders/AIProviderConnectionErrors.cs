namespace OpsPilot.Domain.AIProviders;

public static class AIProviderConnectionErrors
{
    public static readonly Error NameRequired =
        Error.Validation("AiProviders.NameRequired", "Name is required.");

    public static readonly Error NameTooLong = Error.Validation(
        "AiProviders.NameTooLong",
        $"Name must be at most {AIProviderConnection.NameMaxLength} characters."
    );

    public static readonly Error InvalidName =
        Error.Validation("AiProviders.InvalidName", "Name must not contain control characters.");

    public static readonly Error InvalidKind =
        Error.Validation("AiProviders.InvalidProvider", "The provider must be openai-compatible or anthropic.");

    public static readonly Error InvalidModel = Error.Validation(
        "AiProviders.InvalidModel",
        $"The model is required and must be at most {AIProviderConnection.ModelMaxLength} characters without control characters."
    );

    public static readonly Error InvalidBaseUrl = Error.Validation(
        "AiProviders.InvalidBaseUrl",
        $"The base URL must be an absolute http or https address of at most {HttpEndpoint.MaxLength} characters, without a user name, password, query or fragment."
    );

    public static readonly Error EndpointNotAllowed = Error.Validation(
        "AiProviders.EndpointNotAllowed",
        "The base URL is not allowed. A private address or plain http needs an entry in the operator's list of AI endpoints."
    );

    public static readonly Error InvalidApiKey = Error.Validation(
        "AiProviders.InvalidApiKey",
        $"The API key must be 1 to {AIProviderConnection.ApiKeyMaxLength} printable ASCII characters without spaces."
    );

    public static readonly Error ApiKeyRequired =
        Error.Validation("AiProviders.ApiKeyRequired", "This type of provider needs an API key.");

    public static readonly Error ApiKeyRequiredAgain = Error.Validation(
        "AiProviders.ApiKeyRequiredAgain",
        "Send the API key again when the scheme, host or port of the base URL changes."
    );

    public static readonly Error ConsentRequired =
        Error.Validation("AiProviders.ConsentRequired", "Say whether evidence may be sent to this provider.");

    public static readonly Error AddressChanged = Error.Conflict(
        "AiProviders.AddressChanged",
        "Send the current base URL of the provider: consent covers only the address that you have seen."
    );

    public static readonly Error NameTaken =
        Error.Conflict("AiProviders.NameTaken", "An AI provider with this name already exists in the workspace.");

    public static readonly Error NotFound =
        Error.NotFound("AiProviders.NotFound", "The AI provider does not exist.");

    public static Error InvalidTimeout(int maximum) => Error.Validation(
        "AiProviders.InvalidTimeout",
        $"The timeout must be between {AIProviderLimits.MinimumTimeoutSeconds} and {maximum} seconds."
    );

    public static Error InvalidInputTokens(int maximum) => Error.Validation(
        "AiProviders.InvalidInputTokens",
        $"The input limit must be between {AIProviderLimits.MinimumInputTokens} and {maximum} tokens."
    );

    public static Error InvalidOutputTokens(int maximum) => Error.Validation(
        "AiProviders.InvalidOutputTokens",
        $"The output limit must be between {AIProviderLimits.MinimumOutputTokens} and {maximum} tokens."
    );

    public static Error LimitReached(int maximum) =>
        Error.Conflict("AiProviders.LimitReached", $"A workspace can have at most {maximum} AI providers.");
}
