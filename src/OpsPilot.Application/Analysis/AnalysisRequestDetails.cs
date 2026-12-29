using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Analysis;

public sealed record AnalysisRequestSummary(
    Guid Id,
    AnalysisRequestPurpose Purpose,
    AnalysisOrigin Origin,
    int EvidenceCount,
    DateTimeOffset CreatedAt
);

public sealed record AnalysisRequestList(IReadOnlyList<AnalysisRequestSummary> Items);

public sealed record AnalysisRequestDetails(
    Guid Id,
    AnalysisRequestPurpose Purpose,
    AnalysisOrigin Origin,
    IReadOnlyList<Guid> EvidenceIds,
    string Context,
    DateTimeOffset CreatedAt
)
{
    public static AnalysisRequestDetails FromRequest(AnalysisRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new AnalysisRequestDetails(
            request.Id,
            request.Purpose,
            request.Origin,
            request.EvidenceIds,
            request.Context,
            request.CreatedAt
        );
    }
}
