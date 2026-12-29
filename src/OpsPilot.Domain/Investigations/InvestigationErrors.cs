namespace OpsPilot.Domain.Investigations;

public static class InvestigationErrors
{
    public static readonly Error TitleRequired =
        Error.Validation("Investigations.TitleRequired", "Title is required.");

    public static readonly Error TitleTooLong =
        Error.Validation("Investigations.TitleTooLong", $"Title must be at most {Investigation.TitleMaxLength} characters.");

    public static readonly Error DescriptionTooLong =
        Error.Validation(
            "Investigations.DescriptionTooLong",
            $"Description must be at most {Investigation.DescriptionMaxLength} characters."
        );

    public static readonly Error ImpactTooLong =
        Error.Validation("Investigations.ImpactTooLong", $"Impact must be at most {Investigation.ImpactMaxLength} characters.");

    public static readonly Error InvalidText =
        Error.Validation("Investigations.InvalidText", "Title, description and impact must not contain NUL characters.");

    public static readonly Error ServiceNameTooLong =
        Error.Validation(
            "Investigations.ServiceNameTooLong",
            $"Service name must be at most {Investigation.ServiceNameMaxLength} characters."
        );

    public static readonly Error InvalidServiceName =
        Error.Validation("Investigations.InvalidServiceName", "Service name must not contain control characters.");

    public static readonly Error TimeRangeRequired =
        Error.Validation("Investigations.TimeRangeRequired", "A time range with a start and an end is required.");

    public static readonly Error InvalidTimeRange =
        Error.Validation("Investigations.InvalidTimeRange", "The time range start must precede its end.");

    public static readonly Error IntegrationsRequired =
        Error.Validation("Investigations.IntegrationsRequired", "Select at least one integration.");

    public static readonly Error TooManyIntegrations = Error.Validation(
        "Investigations.TooManyIntegrations",
        $"An investigation can use at most {Investigation.MaximumIntegrations} integrations."
    );

    public static readonly Error UnknownIntegration =
        Error.Validation("Investigations.UnknownIntegration", "A selected integration does not exist in the workspace.");

    public static readonly Error IntegrationDisabled =
        Error.Validation("Investigations.IntegrationDisabled", "A selected integration is disabled.");

    public static readonly Error NotFound =
        Error.NotFound("Investigations.NotFound", "The investigation does not exist.");

    public static readonly Error CannotBeCancelled =
        Error.Conflict("Investigations.CannotBeCancelled", "The investigation can no longer be cancelled.");

    public static readonly Error ProcessingFailed =
        Error.Failure("Investigations.ProcessingFailed", "The investigation could not be processed.");

    public static readonly Error ProcessingInterrupted =
        Error.Failure("Investigations.ProcessingInterrupted", "Processing of the investigation was interrupted.");

    public static readonly Error TimeRangeInFuture =
        Error.Validation("Investigations.TimeRangeInFuture", "The time range must not start in the future.");

    public static Error TimeRangeTooLong(TimeSpan maximum) =>
        Error.Validation(
            "Investigations.TimeRangeTooLong",
            $"The time range must not exceed {maximum.TotalHours:0.##} hours."
        );

    public static Error InvalidTransition(InvestigationStatus from, InvestigationStatus to) =>
        Error.Conflict("Investigations.InvalidStateTransition", $"An investigation cannot move from {from} to {to}.");
}
