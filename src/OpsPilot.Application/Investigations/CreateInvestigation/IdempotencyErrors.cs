using OpsPilot.Domain;

namespace OpsPilot.Application.Investigations.CreateInvestigation;

public static class IdempotencyErrors
{
    public static readonly Error InvalidKey =
        Error.Validation("Idempotency.InvalidKey", "The idempotency key must be 1 to 255 printable ASCII characters.");

    public static readonly Error KeyReused =
        Error.Conflict("Idempotency.KeyReused", "The idempotency key was already used with a different request.");
}
