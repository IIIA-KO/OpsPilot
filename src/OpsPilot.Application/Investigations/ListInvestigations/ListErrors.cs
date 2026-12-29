using OpsPilot.Domain;

namespace OpsPilot.Application.Investigations.ListInvestigations;

public static class ListErrors
{
    public static readonly Error InvalidCreatedRange =
        Error.Validation("General.InvalidDateRange", "'from' must not be later than 'to'.");

    public static readonly Error InvalidSearch =
        Error.Validation("General.InvalidSearch", "Search must not contain NUL characters.");

    public static Error SearchTooLong(int maximum) =>
        Error.Validation("General.SearchTooLong", $"Search must be at most {maximum} characters.");
}
