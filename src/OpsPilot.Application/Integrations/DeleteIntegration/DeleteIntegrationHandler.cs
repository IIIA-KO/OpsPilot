using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations.DeleteIntegration;

public sealed class DeleteIntegrationHandler
{
    private readonly IntegrationChanges _changes;
    private readonly IIntegrationRepository _repository;
    private readonly TimeProvider _timeProvider;

    public DeleteIntegrationHandler(
        IntegrationChanges changes,
        IIntegrationRepository repository,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._repository = repository;
        this._timeProvider = timeProvider;
    }

    public Task<Result<IntegrationDetails>> HandleAsync(
        DeleteIntegrationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        return this._changes.ApplyAsync(
            command.WorkspaceId,
            command.IntegrationId,
            integration => this.DeleteAsync(integration, cancellationToken),
            cancellationToken
        );
    }

    private async Task<Result> DeleteAsync(Integration integration, CancellationToken cancellationToken)
    {
        if (await this._repository.IsUsedAsync(integration.WorkspaceId, integration.Id, cancellationToken))
        {
            integration.MarkDeleted(this._timeProvider.GetUtcNow());
        }
        else
        {
            this._repository.Remove(integration);
        }

        this._changes.Audit(integration, "Integration.Deleted");

        return new Success();
    }
}
