using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.Evidence;

// What the AI may still ask for. It is part of the context that the AI gets.
public sealed record EvidenceAllowance(
    IReadOnlyList<EvidenceSignal> Signals,
    DateTimeOffset Earliest,
    DateTimeOffset Latest,
    int MaximumRequests,
    int MaximumItemsPerRequest
);
