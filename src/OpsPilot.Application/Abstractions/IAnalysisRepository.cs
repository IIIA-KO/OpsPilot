using OpsPilot.Application.Analysis;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Abstractions;

public interface IAnalysisRepository
{
    void Add(AnalysisRequest request);

    void Add(InvestigationResult result);

    Task<InvestigationResult?> GetLatestResultAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<AnalysisRequestSummary>> ListRequestsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    );

    Task<AnalysisRequest?> GetRequestAsync(
        Guid workspaceId,
        Guid investigationId,
        Guid requestId,
        CancellationToken cancellationToken
    );
}
