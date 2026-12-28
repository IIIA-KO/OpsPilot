using OpsPilot.Domain;

namespace OpsPilot.AI.Abstractions;

public static class AIProviderErrors
{
    public static readonly Error Unauthorized =
        Error.Problem("Analysis.ProviderUnauthorized", "The AI provider rejected the server's API key.");

    // One answer for unknown, refused and blocked addresses, so that it does not name internal hosts.
    public static readonly Error Unavailable =
        Error.Problem("Analysis.ProviderUnavailable", "The AI provider could not be reached.");

    public static readonly Error Timeout =
        Error.Problem("Analysis.ProviderTimeout", "The AI provider did not answer in time.");

    public static readonly Error Busy =
        Error.Problem("Analysis.ProviderBusy", "Too many AI requests are running. Try again later.");

    public static readonly Error RateLimited =
        Error.Problem("Analysis.ProviderRateLimited", "The AI provider is limiting requests.");

    public static readonly Error NoCredit =
        Error.Problem(
            "Analysis.ProviderNoCredit",
            "The account at the AI provider has no credit left or has reached its spend limit."
        );

    public static readonly Error ModelNotFound =
        Error.Problem("Analysis.ModelNotFound", "The AI provider does not know the configured model or address.");

    public static readonly Error RequestTooLarge =
        Error.Problem("Analysis.RequestTooLarge", "The evidence is too large for the AI provider.");

    public static readonly Error RequestRejected =
        Error.Problem(
            "Analysis.RequestRejected",
            "The AI provider rejected the request. Check the configured model and the limits of the provider account."
        );

    public static readonly Error InvalidResponse =
        Error.Problem("Analysis.InvalidResponse", "The AI provider returned an unexpected response.");

    public static bool IsTransient(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return error.Code == Unavailable.Code
            || error.Code == Timeout.Code
            || error.Code == Busy.Code
            || error.Code == RateLimited.Code;
    }
}
