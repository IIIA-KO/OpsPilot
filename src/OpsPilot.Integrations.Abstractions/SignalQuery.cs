using OpsPilot.Domain.Evidence;

namespace OpsPilot.Integrations.Abstractions;

public sealed record SignalQuery(EvidenceSignal Signal, string ServiceLabel, string? ServiceName, QueryTimeRange TimeRange);
