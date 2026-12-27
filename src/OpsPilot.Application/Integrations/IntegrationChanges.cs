using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations;

public sealed class IntegrationChanges
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IIntegrationRepository _repository;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;

    public IntegrationChanges(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IIntegrationRepository repository,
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
        this._authorization.AuthorizeAsync(workspaceId, WorkspacePermission.ManageIntegrations, cancellationToken);

    public void Audit(Integration integration, string action)
    {
        ArgumentNullException.ThrowIfNull(integration);

        this._audit.Add(new AuditEntry(AuditActorType.User, action, AuditOutcome.Success)
        {
            WorkspaceId = integration.WorkspaceId,
            ActorUserId = this._currentUser.UserId,
            ResourceType = "Integration",
            ResourceId = integration.Id,
            Metadata = new Dictionary<string, string> { ["provider"] = integration.ProviderType.ToString() },
        });
    }

    // The change runs again on fresh data when another request saved first, so it must not reuse the entity of an earlier run.
    public async Task<Result<IntegrationDetails>> ApplyAsync(
        Guid workspaceId,
        Guid integrationId,
        Func<Integration, Task<Result>> change,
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
            Integration? integration = await this._repository.GetAsync(workspaceId, integrationId, cancellationToken);
            if (integration is null)
            {
                return IntegrationErrors.NotFound;
            }

            Result changed = await change(integration);
            if (changed is Error changeError)
            {
                return changeError;
            }

            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return IntegrationDetails.FromIntegration(integration);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }
}
