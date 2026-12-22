using OpsPilot.Domain;

namespace OpsPilot.Application.Investigations;

public static class ConcurrencyErrors
{
    public const int MaximumAttempts = 5;

    public static readonly Error ConcurrentUpdate =
        Error.Conflict("General.ConcurrentUpdate", "The resource was changed by another request. Try again.");
}
