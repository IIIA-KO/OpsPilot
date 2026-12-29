using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class AnalysisRepository : IAnalysisRepository
{
    private readonly OpsPilotDbContext _context;

    public AnalysisRepository(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public void Add(AnalysisRequest request)
    {
        this._context.AnalysisRequests.Add(request);
    }

    public void Add(InvestigationResult result)
    {
        this._context.InvestigationResults.Add(result);
    }

    public void Add(AnalysisRun run)
    {
        this._context.AnalysisRuns.Add(run);
    }

    public Task<InvestigationResult?> GetResultAsync(
        Guid workspaceId,
        Guid investigationId,
        int? version,
        CancellationToken cancellationToken
    )
    {
        return this.Results(workspaceId, investigationId)
            .Where(x => version == null || x.Version == version)
            .OrderBy(x => x.Version)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<InvestigationResult>> ListResultsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return await this.Results(workspaceId, investigationId)
            .OrderBy(x => x.Version)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AnalysisRun>> ListRunsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return await this._context.AnalysisRuns
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AnalysisRequestSummary>> ListRequestsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return await this.Requests(workspaceId, investigationId)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new AnalysisRequestSummary(x.Id, x.Purpose, x.Origin, x.EvidenceIds.Count, x.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public Task<AnalysisRequest?> GetRequestAsync(
        Guid workspaceId,
        Guid investigationId,
        Guid requestId,
        CancellationToken cancellationToken
    )
    {
        return this.Requests(workspaceId, investigationId).SingleOrDefaultAsync(x => x.Id == requestId, cancellationToken);
    }

    private IQueryable<InvestigationResult> Results(Guid workspaceId, Guid investigationId) =>
        this._context.InvestigationResults
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId);

    private IQueryable<AnalysisRequest> Requests(Guid workspaceId, Guid investigationId) =>
        this._context.AnalysisRequests
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId);
}
