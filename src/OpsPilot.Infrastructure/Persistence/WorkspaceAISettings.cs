using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Persistence.Records;

namespace OpsPilot.Infrastructure.Persistence;

internal sealed class WorkspaceAISettings : IWorkspaceAISettings
{
    private readonly OpsPilotDbContext _context;
    private readonly TimeProvider _timeProvider;

    public WorkspaceAISettings(OpsPilotDbContext context, TimeProvider timeProvider)
    {
        this._context = context;
        this._timeProvider = timeProvider;
    }

    public Task<bool> IsAnalysisEnabledAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return this._context.Workspaces.AnyAsync(x => x.Id == workspaceId && x.AIAnalysisEnabled, cancellationToken);
    }

    public async Task<bool> SetAnalysisEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken)
    {
        WorkspaceRecord workspace = await this._context.Workspaces.SingleAsync(x => x.Id == workspaceId, cancellationToken);
        if (workspace.AIAnalysisEnabled == enabled)
        {
            return false;
        }

        workspace.AIAnalysisEnabled = enabled;
        workspace.UpdatedAt = this._timeProvider.GetUtcNow();

        return true;
    }
}
