namespace OpsPilot.Domain.Integrations;

public static class IntegrationErrors
{
    public static readonly Error NameRequired =
        Error.Validation("Integrations.NameRequired", "Name is required.");

    public static readonly Error NameTooLong =
        Error.Validation("Integrations.NameTooLong", $"Name must be at most {Integration.NameMaxLength} characters.");

    public static readonly Error InvalidName =
        Error.Validation("Integrations.InvalidName", "Name must not contain control characters.");

    public static readonly Error InvalidProvider =
        Error.Validation("Integrations.InvalidProvider", "Provider must be prometheus or loki.");

    public static readonly Error InvalidBaseUrl = Error.Validation(
        "Integrations.InvalidBaseUrl",
        $"The base URL must be an absolute http or https address of at most {IntegrationEndpoint.MaxLength} characters, without a user name, password, query or fragment."
    );

    public static readonly Error EndpointNotAllowed =
        Error.Validation("Integrations.EndpointNotAllowed", "The base URL points to an address that is not allowed.");

    public static readonly Error InvalidServiceLabel = Error.Validation(
        "Integrations.InvalidServiceLabel",
        $"The service label must be at most {IntegrationSettings.ServiceLabelMaxLength} letters, digits and underscores, and must not start with a digit."
    );

    public static readonly Error CredentialsRequired = Error.Validation(
        "Integrations.CredentialsRequired",
        "Send the credentials again when the scheme, host or port of the base URL changes."
    );

    public static readonly Error NameTaken =
        Error.Conflict("Integrations.NameTaken", "An integration with this name already exists in the workspace.");

    public static readonly Error Disabled =
        Error.Conflict("Integrations.Disabled", "The integration is disabled.");

    public static readonly Error NotFound =
        Error.NotFound("Integrations.NotFound", "The integration does not exist.");

    public static Error InvalidTimeout(int maximumSeconds) =>
        Error.Validation("Integrations.InvalidTimeout", $"The timeout must be between 1 and {maximumSeconds} seconds.");

    public static Error LimitReached(int maximum) =>
        Error.Conflict("Integrations.LimitReached", $"A workspace can have at most {maximum} integrations.");
}
