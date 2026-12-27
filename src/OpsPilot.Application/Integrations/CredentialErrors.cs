using OpsPilot.Domain;

namespace OpsPilot.Application.Integrations;

public static class CredentialErrors
{
    public static readonly Error InvalidType =
        Error.Validation("Integrations.InvalidCredentialType", "The credential type must be none, bearerToken or basic.");

    public static readonly Error InvalidToken = Error.Validation(
        "Integrations.InvalidToken",
        $"The bearer token must be 1 to {CredentialsInput.SecretMaxLength} printable ASCII characters without spaces."
    );

    public static readonly Error InvalidBasic = Error.Validation(
        "Integrations.InvalidBasicCredentials",
        "Basic credentials need a user name without a colon and a password, both without control characters."
    );
}
