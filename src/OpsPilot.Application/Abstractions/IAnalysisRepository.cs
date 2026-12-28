using OpsPilot.Application.Analysis;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Abstractions;

public interface IAnalysisRepository
{
    void Add(AnalysisRequest request);

    void Add(InvestigationResult result);

    void Add(AnalysisRun run);

    // Without a version: the first result.
    Task<InvestigationResult?> GetResultAsync(
        Guid workspaceId,
        Guid investigationId,
        int? version,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<InvestigationResult>> ListResultsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    );

    Task<IReadOnlyList<AnalysisRun>> ListRunsAsync(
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
