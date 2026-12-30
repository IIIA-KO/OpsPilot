using Microsoft.EntityFrameworkCore;
using OpsPilot.Domain.Investigations;
using OpsPilot.Infrastructure.Persistence;

namespace OpsPilot.Infrastructure.Demo;

internal static class DemoInvestigations
{
    public static async Task<int> DeleteAsync(
        OpsPilotDbContext context,
        Guid workspaceId,
        Guid[] ids,
        CancellationToken cancellationToken
    )
    {
        // In foreign key order.
        await context.Evidence
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.EvidenceRequests
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.EvidenceCollections
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.AnalysisRequests
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.AnalysisRuns
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.InvestigationResults
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.RcaDocuments
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.Jobs
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.Set<InvestigationIntegration>()
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.InvestigationId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.IdempotencyRecords
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.ResourceId))
            .ExecuteDeleteAsync(cancellationToken);

        return await context.Investigations
            .Where(x => x.WorkspaceId == workspaceId && ids.Contains(x.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
