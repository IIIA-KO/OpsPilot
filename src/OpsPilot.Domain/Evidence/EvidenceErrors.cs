namespace OpsPilot.Domain.Evidence;

public static class EvidenceErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Evidence.NotFound", "This evidence does not exist, or it was removed after its retention time.");

    public static readonly Error NoSourceAvailable =
        Error.Problem("Evidence.NoSourceAvailable", "No evidence could be collected, because every selected integration failed.");
}
