using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations.ReplaceCredentials;

public sealed class ReplaceCredentialsHandler
{
    private readonly IntegrationChanges _changes;
    private readonly ICredentialProtector _protector;
    private readonly TimeProvider _timeProvider;

    public ReplaceCredentialsHandler(
        IntegrationChanges changes,
        ICredentialProtector protector,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._protector = protector;
        this._timeProvider = timeProvider;
    }

    public Task<Result<IntegrationDetails>> HandleAsync(
        ReplaceCredentialsCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        string? baseUrl = null;

        return this._changes.ApplyAsync(
            command.WorkspaceId,
            command.IntegrationId,
            integration =>
            {
                // On a second attempt the address can be another one, which must not get this secret.
                baseUrl ??= integration.BaseUrl;

                return Task.FromResult(
                    baseUrl == integration.BaseUrl
                        ? this.Replace(integration, command.Credentials)
                        : ConcurrencyErrors.ConcurrentUpdate
                );
            },
            cancellationToken
        );
    }

    private Result Replace(Integration integration, CredentialsInput credentials)
    {
        ProtectedCredentials? replacement = null;
        if (!credentials.IsNone)
        {
            Result<ProtectedCredentials> secret = credentials.Protect(
                this._protector,
                new CredentialOwner(integration.WorkspaceId, integration.Id, integration.BaseUrl)
            );
            if (secret is Error error)
            {
                return error;
            }

            replacement = (ProtectedCredentials)secret.Value!;
        }

        integration.ReplaceCredentials(replacement, this._timeProvider.GetUtcNow());
        this._changes.Audit(integration, "Integration.CredentialsReplaced");

        return new Success();
    }
}
