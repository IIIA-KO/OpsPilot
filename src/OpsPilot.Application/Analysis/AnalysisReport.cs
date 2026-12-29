using System.Text.Json.Serialization;

namespace OpsPilot.Application.Analysis;

[JsonConverter(typeof(JsonStringEnumConverter<Rating>))]
public enum Rating
{
    Low = 0,
    Medium = 1,
    High = 2,
}

[JsonConverter(typeof(JsonStringEnumConverter<SeverityLevel>))]
public enum SeverityLevel
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3,
}

[JsonConverter(typeof(JsonStringEnumConverter<CorrelationKind>))]
public enum CorrelationKind
{
    TemporalCorrelation = 0,
    SharedAttribute = 1,
}

[JsonConverter(typeof(JsonStringEnumConverter<ActionType>))]
public enum ActionType
{
    Investigation = 0,
    Diagnostic = 1,
    Mitigation = 2,
    Prevention = 3,
}

[JsonConverter(typeof(JsonStringEnumConverter<ActionArea>))]
public enum ActionArea
{
    Code = 0,
    Configuration = 1,
    Data = 2,
    Guard = 3,
    Process = 4,
}

public sealed record AnalysisReport(
    string SchemaVersion,
    string Summary,
    SeverityAssessment SeverityAssessment,
    IReadOnlyList<ImpactEntry> Impact,
    IReadOnlyList<TimelineEntry> Timeline,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<Hypothesis> Hypotheses,
    IReadOnlyList<Correlation> Correlations,
    IReadOnlyList<RecommendedAction> RecommendedActions,
    IReadOnlyList<MissingInformation> MissingInformation,
    IReadOnlyList<string> Limitations,
    ConfidenceAssessment OverallConfidence
)
{
    // Results from before schema 1.1 have neither text and no areas, and those from before 1.2 have no chain.
    public string? ProblemStatement { get; init; }

    public string? PlainExplanation { get; init; }

    // From the reported problem back to the cause of the first hypothesis.
    public IReadOnlyList<CauseStep> CauseChain { get; init; } = [];

    // The application writes both properties. The schema rejects an answer that has one of them.
    public IReadOnlyList<ConfidenceChange> ConfidenceChanges { get; init; } = [];

    // Models also name evidence in their sentences ("see E5"), so a reader needs to look a name up.
    public IReadOnlyDictionary<string, Guid> EvidenceNames { get; init; } = new Dictionary<string, Guid>();
}

// HypothesisId is null for the overall confidence.
public sealed record ConfidenceChange(string? HypothesisId, Rating From, Rating To, string Reason);

public sealed record SeverityAssessment(SeverityLevel Level, string Explanation);

public sealed record CauseStep(string Statement, string Explanation, IReadOnlyList<Guid> EvidenceIds);

public sealed record ImpactEntry(string Description, IReadOnlyList<Guid> EvidenceIds);

public sealed record TimelineEntry(DateTimeOffset Time, string Description, IReadOnlyList<Guid> EvidenceIds);

public sealed record Finding(string Title, string Description, Rating Importance, IReadOnlyList<Guid> EvidenceIds);

public sealed record Hypothesis(
    string Id,
    string Title,
    string Description,
    string Reasoning,
    Rating Confidence,
    IReadOnlyList<Guid> SupportingEvidenceIds,
    IReadOnlyList<Guid> ContradictingEvidenceIds,
    IReadOnlyList<string> WouldConfirm,
    IReadOnlyList<string> WouldDisprove
);

public sealed record Correlation(
    string Title,
    string Description,
    CorrelationKind Relationship,
    Rating Confidence,
    IReadOnlyList<Guid> EvidenceIds
);

public sealed record RecommendedAction(
    string Title,
    string Description,
    ActionType Type,
    Rating Priority,
    IReadOnlyList<string> RelatedHypothesisIds,
    IReadOnlyList<Guid> EvidenceIds,
    string Validation
)
{
    public ActionArea? Area { get; init; }
}

public sealed record MissingInformation(string Description, string WhyItMatters, string SuggestedSource);

public sealed record ConfidenceAssessment(Rating Level, string Explanation);
