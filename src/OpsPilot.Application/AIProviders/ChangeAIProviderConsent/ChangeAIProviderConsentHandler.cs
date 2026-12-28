using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders.ChangeAIProviderConsent;

public sealed class ChangeAIProviderConsentHandler
{
    private readonly AIProviderChanges _changes;
    private readonly ICurrentUser _currentUser;
    private readonly TimeProvider _timeProvider;

    public ChangeAIProviderConsentHandler(AIProviderChanges changes, ICurrentUser currentUser, TimeProvider timeProvider)
    {
        this._changes = changes;
        this._currentUser = currentUser;
        this._timeProvider = timeProvider;
    }

    public Task<Result<AIProviderDetails>> HandleAsync(
        ChangeAIProviderConsentCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        return this._changes.ApplyAsync(
            command.WorkspaceId,
            command.ProviderId,
            provider => Task.FromResult(this.Change(provider, command)),
            cancellationToken
        );
    }

    private Result Change(AIProviderConnection provider, ChangeAIProviderConsentCommand command)
    {
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        switch (command.Allowed)
        {
            case null:
                return AIProviderConnectionErrors.ConsentRequired;
            case false:
                if (provider.WithdrawConsent(now))
                {
                    this._changes.Audit(provider, "AIProvider.ConsentWithdrawn");
                }

                return new Success();
            default:
                // Someone else may have changed the address since this person looked at it.
                if (HttpEndpoint.Create(command.BaseUrl, AIProviderConnectionErrors.InvalidBaseUrl) is not HttpEndpoint seen
                    || seen.Value != provider.BaseUrl)
                {
                    return AIProviderConnectionErrors.AddressChanged;
                }

                if (provider.GrantConsent(this._currentUser.UserId, now))
                {
                    this._changes.Audit(provider, "AIProvider.ConsentGranted");
                }

                return new Success();
        }
    }
}
