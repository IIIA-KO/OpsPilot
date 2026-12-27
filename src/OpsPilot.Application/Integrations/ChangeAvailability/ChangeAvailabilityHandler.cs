using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations.ChangeAvailability;

public sealed class ChangeAvailabilityHandler
{
    private readonly IntegrationChanges _changes;
    private readonly TimeProvider _timeProvider;

    public ChangeAvailabilityHandler(IntegrationChanges changes, TimeProvider timeProvider)
    {
        this._changes = changes;
        this._timeProvider = timeProvider;
    }

    public Task<Result<IntegrationDetails>> HandleAsync(
        ChangeAvailabilityCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        return this._changes.ApplyAsync(
            command.WorkspaceId,
            command.IntegrationId,
            integration =>
            {
                this.Change(integration, command.Enabled);

                return Task.FromResult<Result>(new Success());
            },
            cancellationToken
        );
    }

    private void Change(Integration integration, bool enabled)
    {
        if (enabled == (integration.Status != IntegrationStatus.Disabled))
        {
            return;
        }

        if (enabled)
        {
            integration.Enable(this._timeProvider.GetUtcNow());
        }
        else
        {
            integration.Disable(this._timeProvider.GetUtcNow());
        }

        this._changes.Audit(integration, enabled ? "Integration.Enabled" : "Integration.Disabled");
    }
}
