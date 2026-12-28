using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Application.AIProviders.DeleteAIProvider;

public sealed class DeleteAIProviderHandler
{
    private readonly AIProviderChanges _changes;
    private readonly IWorkspaceAISettings _settings;
    private readonly TimeProvider _timeProvider;

    public DeleteAIProviderHandler(AIProviderChanges changes, IWorkspaceAISettings settings, TimeProvider timeProvider)
    {
        this._changes = changes;
        this._settings = settings;
        this._timeProvider = timeProvider;
    }

    public Task<Result<AIProviderDetails>> HandleAsync(
        DeleteAIProviderCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        return this._changes.ApplyAsync(
            command.WorkspaceId,
            command.ProviderId,
            async provider =>
            {
                // No other provider takes its place: evidence would go to a server that nobody chose.
                await this._settings.ClearDefaultProviderAsync(command.WorkspaceId, provider.Id, cancellationToken);
                provider.MarkDeleted(this._timeProvider.GetUtcNow());
                this._changes.Audit(provider, "AIProvider.Deleted");

                return new Success();
            },
            cancellationToken
        );
    }
}
