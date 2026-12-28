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

    public Task<InvestigationResult?> GetLatestResultAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return this._context.InvestigationResults
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId)
            .OrderByDescending(x => x.Version)
            .FirstOrDefaultAsync(cancellationToken);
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
            .Select(x => new AnalysisRequestSummary(x.Id, x.Origin, x.EvidenceIds.Count, x.CreatedAt))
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

    private IQueryable<AnalysisRequest> Requests(Guid workspaceId, Guid investigationId) =>
        this._context.AnalysisRequests
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId);
}
