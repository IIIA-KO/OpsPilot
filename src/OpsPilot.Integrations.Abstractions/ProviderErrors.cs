using OpsPilot.Domain;

namespace OpsPilot.Integrations.Abstractions;

public static class ProviderErrors
{
    public static readonly Error Unauthorized =
        Error.Problem("Integrations.Unauthorized", "The provider rejected the credentials.");

    // One answer for unknown, refused and blocked addresses, so that it does not name internal hosts.
    public static readonly Error Unavailable =
        Error.Problem("Integrations.Unavailable", "The integration could not be reached.");

    public static readonly Error Timeout =
        Error.Problem("Integrations.Timeout", "The provider did not answer in time.");

    public static readonly Error Busy =
        Error.Problem("Integrations.Busy", "Too many provider requests are running. Try again later.");

    public static readonly Error RateLimited =
        Error.Problem("Integrations.RateLimited", "The provider is limiting requests.");

    public static readonly Error InvalidResponse =
        Error.Problem("Integrations.InvalidResponse", "The provider returned an unexpected response. Check the base URL.");

    public static readonly Error UnsupportedResult =
        Error.Problem("Integrations.UnsupportedResult", "The provider returned a result type that is not supported.");

    public static readonly Error QueryRejected =
        Error.Problem("Integrations.QueryRejected", "The provider rejected the query.");

    public static readonly Error QueryLimitExceeded =
        Error.Problem("Integrations.QueryLimitExceeded", "The query or its result exceeds the allowed limits.");

    public static readonly Error InvalidQuery =
        Error.Problem("Integrations.InvalidQuery", "The query, its time range or its step is not valid.");

    public static readonly Error UnsupportedCapability =
        Error.Problem("Integrations.UnsupportedCapability", "The provider does not support this operation.");

    public static readonly Error CredentialsUnavailable =
        Error.Problem("Integrations.CredentialsUnavailable", "The stored credentials cannot be read. Enter them again.");

    public static bool IsTransient(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return error == Unavailable || error == Timeout || error == RateLimited || error == Busy;
    }
}
