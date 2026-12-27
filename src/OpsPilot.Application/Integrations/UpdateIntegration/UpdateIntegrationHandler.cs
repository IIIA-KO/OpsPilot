using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations.UpdateIntegration;

public sealed class UpdateIntegrationHandler
{
    private readonly IntegrationChanges _changes;
    private readonly IntegrationValidator _validator;
    private readonly IIntegrationRepository _repository;
    private readonly ICredentialProtector _protector;
    private readonly TimeProvider _timeProvider;

    public UpdateIntegrationHandler(
        IntegrationChanges changes,
        IntegrationValidator validator,
        IIntegrationRepository repository,
        ICredentialProtector protector,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._validator = validator;
        this._repository = repository;
        this._protector = protector;
        this._timeProvider = timeProvider;
    }

    public Task<Result<IntegrationDetails>> HandleAsync(
        UpdateIntegrationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        return this._changes.ApplyAsync(
            command.WorkspaceId,
            command.IntegrationId,
            integration => this.UpdateAsync(integration, command, cancellationToken),
            cancellationToken
        );
    }

    private async Task<Result> UpdateAsync(
        Integration integration,
        UpdateIntegrationCommand command,
        CancellationToken cancellationToken
    )
    {
        Result<ValidConfiguration> validated = this._validator.Validate(
            command.Name,
            command.Configuration,
            command.Credentials
        );
        if (validated is not ValidConfiguration configuration)
        {
            return (Error)validated.Value!;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        if (command.Credentials is { } credentials)
        {
            ProtectedCredentials? replacement = null;
            if (!credentials.IsNone)
            {
                Result<ProtectedCredentials> secret = credentials.Protect(
                    this._protector,
                    new CredentialOwner(integration.WorkspaceId, integration.Id, configuration.Endpoint.Value)
                );
                if (secret is Error secretError)
                {
                    return secretError;
                }

                replacement = (ProtectedCredentials)secret.Value!;
            }

            // Before the address, so that the old secret never meets the new one.
            integration.ReplaceCredentials(null, now);
            Result moved = integration.Update(command.Name, configuration.Endpoint, configuration.Settings, now);
            if (moved is Error moveError)
            {
                return moveError;
            }

            integration.ReplaceCredentials(replacement, now);
            this._changes.Audit(integration, "Integration.CredentialsReplaced");
        }
        else
        {
            Result updated = integration.Update(command.Name, configuration.Endpoint, configuration.Settings, now);
            if (updated is Error updateError)
            {
                return updateError;
            }
        }

        if (await this._repository.IsNameTakenAsync(
            integration.WorkspaceId,
            integration.Name,
            integration.Id,
            cancellationToken
        ))
        {
            return IntegrationErrors.NameTaken;
        }

        this._changes.Audit(integration, "Integration.Updated");

        return new Success();
    }
}
