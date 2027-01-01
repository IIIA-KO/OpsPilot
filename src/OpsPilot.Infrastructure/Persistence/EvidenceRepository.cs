using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class EvidenceRepository : IEvidenceRepository
{
    private const int CleanupBatchSize = 100;

    private readonly OpsPilotDbContext _context;

    public EvidenceRepository(OpsPilotDbContext context)
    {
        this._context = context;
    }

    public async Task<IReadOnlyList<EvidenceCollection>> ListCollectionsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return await this._context.EvidenceCollections
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EvidenceItem>> ListItemsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return await this._context.Evidence
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId)
            // The first copy of a repeated line is used, and the site has to choose the same one.
            .OrderBy(x => x.EventTimestamp ?? x.CollectedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EvidenceSummary>> ListSummariesAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return await this._context.Evidence
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId)
            .OrderBy(x => x.EventTimestamp ?? x.CollectedAt)
            .ThenBy(x => x.Id)
            .Select(x => new EvidenceSummary(
                x.Id,
                x.Type,
                x.Signal,
                x.Source,
                x.SourceIntegrationId,
                x.Summary,
                x.Type == EvidenceType.Metric ? x.Content : null,
                x.EventTimestamp,
                x.CollectedAt,
                x.RequestId
            ))
            .ToListAsync(cancellationToken);
    }

    public Task<EvidenceItem?> GetItemAsync(
        Guid workspaceId,
        Guid investigationId,
        Guid evidenceId,
        CancellationToken cancellationToken
    )
    {
        return this._context.Evidence
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId && x.Id == evidenceId,
                cancellationToken
            );
    }

    public async Task<IReadOnlyList<EvidenceRequest>> ListRequestsAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        return await this._context.EvidenceRequests
            .AsNoTracking()
            .Where(x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId)
            .OrderBy(x => x.Round)
            .ThenBy(x => x.Position)
            .ToListAsync(cancellationToken);
    }

    public void Add(EvidenceRequest request, IEnumerable<EvidenceItem> items)
    {
        this._context.EvidenceRequests.Add(request);
        this._context.Evidence.AddRange(items);
    }

    public Task<bool> HasItemsAsync(Guid workspaceId, Guid investigationId, CancellationToken cancellationToken)
    {
        return this._context.Evidence.AnyAsync(
            x => x.WorkspaceId == workspaceId && x.InvestigationId == investigationId,
            cancellationToken
        );
    }

    public void Add(EvidenceCollection collection, IEnumerable<EvidenceItem> items)
    {
        this._context.EvidenceCollections.Add(collection);
        this._context.Evidence.AddRange(items);
    }

    public void Replace(EvidenceCollection collection, IEnumerable<EvidenceItem> items)
    {
        this._context.EvidenceCollections.Update(collection);
        this._context.Evidence.AddRange(items);
    }

    // The row locks make a retry of an old investigation wait, so that it never finds only half of its evidence.
    public async Task<int> RemoveOfFinishedInvestigationsAsync(
        DateTimeOffset cutoff,
        IReadOnlyCollection<Guid> except,
        CancellationToken cancellationToken
    )
    {
        Guid[] kept = [.. except];
        await using IDbContextTransaction transaction =
            await this._context.Database.BeginTransactionAsync(cancellationToken);

        List<FinishedInvestigation> candidates = await this._context.Database.SqlQuery<FinishedInvestigation>($"""
            SELECT i.workspace_id, i.id
            FROM investigations AS i
            WHERE i.status IN ('Completed', 'Failed', 'Cancelled')
                AND i.updated_at < {cutoff}
                AND i.id <> ALL({kept})
                AND NOT EXISTS (
                    SELECT 1 FROM background_jobs AS j
                    WHERE j.investigation_id = i.id AND j.status IN ('Pending', 'Processing'))
                AND (
                    EXISTS (
                        SELECT 1 FROM evidence_collections AS c
                        WHERE c.workspace_id = i.workspace_id AND c.investigation_id = i.id)
                    OR EXISTS (
                        SELECT 1 FROM evidence AS e
                        WHERE e.workspace_id = i.workspace_id AND e.investigation_id = i.id)
                    OR EXISTS (
                        SELECT 1 FROM evidence_requests AS q
                        WHERE q.workspace_id = i.workspace_id AND q.investigation_id = i.id)
                    OR EXISTS (
                        SELECT 1 FROM analysis_requests AS r
                        WHERE r.workspace_id = i.workspace_id AND r.investigation_id = i.id))
            ORDER BY i.updated_at
            LIMIT {CleanupBatchSize}
            FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        if (candidates.Count == 0)
        {
            return 0;
        }

        // Looks again under the lock, because a new analysis may have been queued since the first query began.
        // The write changes the row version, so an analysis that starts now conflicts and sees that the evidence is gone.
        Guid[] candidateIds = [.. candidates.Select(x => x.Id)];
        List<FinishedInvestigation> finished = await this._context.Database.SqlQuery<FinishedInvestigation>($"""
            UPDATE investigations AS i
            SET updated_at = i.updated_at
            WHERE i.id = ANY({candidateIds})
                AND NOT EXISTS (
                    SELECT 1 FROM background_jobs AS j
                    WHERE j.investigation_id = i.id AND j.status IN ('Pending', 'Processing'))
            RETURNING i.workspace_id, i.id
            """).ToListAsync(cancellationToken);

        Guid[] workspaceIds = [.. finished.Select(x => x.WorkspaceId).Distinct()];
        Guid[] investigationIds = [.. finished.Select(x => x.Id)];
        int removed = await this._context.Evidence
            .Where(x => workspaceIds.Contains(x.WorkspaceId) && investigationIds.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        removed += await this._context.EvidenceRequests
            .Where(x => workspaceIds.Contains(x.WorkspaceId) && investigationIds.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        removed += await this._context.EvidenceCollections
            .Where(x => workspaceIds.Contains(x.WorkspaceId) && investigationIds.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        // They hold a copy of the evidence, so they must not outlive it.
        removed += await this._context.AnalysisRequests
            .Where(x => workspaceIds.Contains(x.WorkspaceId) && investigationIds.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return removed;
    }

    private sealed record FinishedInvestigation(Guid WorkspaceId, Guid Id);
}
