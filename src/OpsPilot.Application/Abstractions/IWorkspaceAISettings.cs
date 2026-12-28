namespace OpsPilot.Application.Abstractions;

public interface IWorkspaceAISettings
{
    Task<bool> IsAnalysisEnabledAsync(Guid workspaceId, CancellationToken cancellationToken);

    // True when the value is different from before. The change is saved with the unit of work.
    Task<bool> SetAnalysisEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken);
}
