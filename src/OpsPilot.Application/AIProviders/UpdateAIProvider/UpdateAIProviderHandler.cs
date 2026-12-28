using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders.UpdateAIProvider;

public sealed class UpdateAIProviderHandler
{
    private readonly AIProviderChanges _changes;
    private readonly AIProviderValidator _validator;
    private readonly AIProviderConnector _connector;
    private readonly IAIProviderRepository _repository;
    private readonly TimeProvider _timeProvider;

    public UpdateAIProviderHandler(
        AIProviderChanges changes,
        AIProviderValidator validator,
        AIProviderConnector connector,
        IAIProviderRepository repository,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._validator = validator;
        this._connector = connector;
        this._repository = repository;
        this._timeProvider = timeProvider;
    }

    public Task<Result<AIProviderDetails>> HandleAsync(
        UpdateAIProviderCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        return this._changes.ApplyAsync(
            command.WorkspaceId,
            command.ProviderId,
            provider => this.UpdateAsync(provider, command.Input, cancellationToken),
            cancellationToken
        );
    }

    private async Task<Result> UpdateAsync(
        AIProviderConnection provider,
        AIProviderInput input,
        CancellationToken cancellationToken
    )
    {
        Result<ValidAIProvider> validated = this._validator.Validate(provider.Kind, input);
        if (validated is not ValidAIProvider valid)
        {
            return (Error)validated.Value!;
        }

        ProtectedCredentials? replacement = null;
        if (input.ApiKey is { } apiKey)
        {
            Result<ProtectedCredentials> secret = this._connector.ProtectApiKey(provider, valid.Endpoint, apiKey);
            if (secret is not ProtectedCredentials encrypted)
            {
                return (Error)secret.Value!;
            }

            replacement = encrypted;
        }

        bool hadConsent = provider.HasConsent;
        string previousBaseUrl = provider.BaseUrl;
        Result updated = provider.Update(
            input.Name,
            valid.Endpoint,
            input.Model,
            valid.Limits,
            replacement,
            this._timeProvider.GetUtcNow()
        );
        if (updated is Error updateError)
        {
            return updateError;
        }

        if (await this._repository.IsNameTakenAsync(provider.WorkspaceId, provider.Name, provider.Id, cancellationToken))
        {
            return AIProviderConnectionErrors.NameTaken;
        }

        this._changes.Audit(provider, "AIProvider.Updated");
        if (replacement is not null)
        {
            this._changes.Audit(provider, "AIProvider.ApiKeyReplaced");
        }

        if (hadConsent && !provider.HasConsent)
        {
            this._changes.Audit(provider, "AIProvider.ConsentWithdrawn", previousBaseUrl);
        }

        return new Success();
    }
}
