using OpsPilot.Application.Analysis;

namespace OpsPilot.Application.Abstractions;

public interface IWorkspaceAISettings
{
    Task<AISettings> GetAsync(Guid workspaceId, CancellationToken cancellationToken);

    // Changes are saved with the unit of work. True when the value is different from before.
    Task<bool> SetAnalysisEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken);

    Task<bool> SetEvidenceRequestsEnabledAsync(Guid workspaceId, bool enabled, CancellationToken cancellationToken);

    Task<bool> SetDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken);

    Task ClearDefaultProviderAsync(Guid workspaceId, Guid providerId, CancellationToken cancellationToken);
}
