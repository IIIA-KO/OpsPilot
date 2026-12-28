using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders;

public sealed class AIProviderChanges
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IAIProviderRepository _repository;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;

    public AIProviderChanges(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IAIProviderRepository repository,
        IAuditWriter audit,
        IUnitOfWork unitOfWork
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._repository = repository;
        this._audit = audit;
        this._unitOfWork = unitOfWork;
    }

    public Task<Result> AuthorizeAsync(Guid workspaceId, CancellationToken cancellationToken) =>
        this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageAISettings, cancellationToken);

    public void Audit(AIProviderConnection provider, string action, string? baseUrl = null)
    {
        ArgumentNullException.ThrowIfNull(provider);

        this._audit.Add(new AuditEntry(AuditActorType.User, action, AuditOutcome.Success)
        {
            WorkspaceId = provider.WorkspaceId,
            ActorUserId = this._currentUser.UserId,
            ResourceType = "AIProvider",
            ResourceId = provider.Id,
            // Consent is worth little in the record without the server that it was given for.
            Metadata = new Dictionary<string, string>
            {
                ["type"] = provider.Kind.ToString(),
                ["server"] = new Uri(baseUrl ?? provider.BaseUrl, UriKind.Absolute).GetLeftPart(UriPartial.Authority),
            },
        });
    }

    // The change runs again on fresh data when another request saved first, so it must not reuse the entity of an earlier run.
    public async Task<Result<AIProviderDetails>> ApplyAsync(
        Guid workspaceId,
        Guid providerId,
        Func<AIProviderConnection, Task<Result>> change,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(change);

        Result access = await this.AuthorizeAsync(workspaceId, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            AIProviderConnection? provider = await this._repository.GetAsync(workspaceId, providerId, cancellationToken);
            if (provider is null)
            {
                return AIProviderConnectionErrors.NotFound;
            }

            Result changed = await change(provider);
            if (changed is Error changeError)
            {
                return changeError;
            }

            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return AIProviderDetails.FromProvider(provider);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }
}
