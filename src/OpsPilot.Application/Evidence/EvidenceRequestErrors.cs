using OpsPilot.Domain;

namespace OpsPilot.Application.Evidence;

public static class EvidenceRequestErrors
{
    public static readonly Error UnknownSignal =
        Error.Validation("EvidenceRequests.UnknownSignal", "The signal is not on the list, or no integration of the investigation has it.");

    public static readonly Error InvalidService =
        Error.Validation("EvidenceRequests.InvalidService", "The request needs one service name of at most 200 characters.");

    public static readonly Error InvalidTimeRange =
        Error.Validation("EvidenceRequests.InvalidTimeRange", "The time range is missing, empty or outside the allowed time.");

    public static readonly Error Duplicate =
        Error.Validation("EvidenceRequests.Duplicate", "The same evidence was already requested.");

    public static readonly Error SwitchedOff =
        Error.Validation("EvidenceRequests.SwitchedOff", "The workspace switched evidence requests off before this one ran.");

    public static readonly Error LimitReached =
        Error.Validation("EvidenceRequests.LimitReached", "The limit of evidence requests is reached.");
}
