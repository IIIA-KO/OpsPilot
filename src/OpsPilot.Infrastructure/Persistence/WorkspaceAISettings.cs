using Microsoft.EntityFrameworkCore;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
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

    public async Task<AISettings> GetAsync(Guid workspaceId, CancellationToken cancellationToken)
    {
        return await this._context.Workspaces
            .Where(x => x.Id == workspaceId)
            .Select(x => new AISettings(
                x.AIAnalysisEnabled,
                // A provider deleted at the moment when it became the default can leave its ID behind.
                this._context.AIProviders
                    .Where(y => y.WorkspaceId == x.Id && y.Id == x.DefaultAIProviderId && y.DeletedAt == null)
                    .Select(y => (Guid?)y.Id)
                    .SingleOrDefault(),
                x.AIEvidenceRequestsEnabled
            ))
            .SingleOrDefaultAsync(cancellationToken) ?? new AISettings(false, null);
    }

    public async Task<bool> SetAnalysisEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken)
    {
        WorkspaceRecord workspace = await this.LoadAsync(workspaceId, cancellationToken);
        if (workspace.AIAnalysisEnabled == enabled)
        {
            return false;
        }

        workspace.AIAnalysisEnabled = enabled;
        workspace.UpdatedAt = this._timeProvider.GetUtcNow();

        return true;
    }

    public async Task<bool> SetEvidenceRequestsEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken)
    {
        WorkspaceRecord workspace = await this.LoadAsync(workspaceId, cancellationToken);
        if (workspace.AIEvidenceRequestsEnabled == enabled)
        {
            return false;
        }

        workspace.AIEvidenceRequestsEnabled = enabled;
        workspace.UpdatedAt = this._timeProvider.GetUtcNow();

        return true;
    }

    public async Task<bool> SetDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken)
    {
        WorkspaceRecord workspace = await this.LoadAsync(workspaceId, cancellationToken);
        if (workspace.DefaultAIProviderId == providerId)
        {
            return false;
        }

        workspace.DefaultAIProviderId = providerId;
        workspace.UpdatedAt = this._timeProvider.GetUtcNow();

        return true;
    }

    public async Task ClearDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken)
    {
        WorkspaceRecord workspace = await this.LoadAsync(workspaceId, cancellationToken);
        if (workspace.DefaultAIProviderId == providerId)
        {
            workspace.DefaultAIProviderId = null;
            workspace.UpdatedAt = this._timeProvider.GetUtcNow();
        }
    }

    private Task<WorkspaceRecord> LoadAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        this._context.Workspaces.SingleAsync(x => x.Id == workspaceId, cancellationToken);
}
