using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.CancelInvestigation;

public sealed class CancelInvestigationHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _repository;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public CancelInvestigationHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IInvestigationRepository repository,
        IAuditWriter audit,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._repository = repository;
        this._audit = audit;
        this._unitOfWork = unitOfWork;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<InvestigationDetails>> HandleAsync(
        CancelInvestigationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._authorization.AuthorizeAsync(
            command.WorkspaceId,
            WorkspacePermission.CancelInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            Investigation? investigation = await this._repository.GetAsync(
                command.WorkspaceId,
                command.InvestigationId,
                cancellationToken
            );
            if (investigation is null)
            {
                return InvestigationErrors.NotFound;
            }

            if (investigation.CreatedByUserId != this._currentUser.UserId)
            {
                Result anyAccess = await this._authorization.AuthorizeAsync(
                    command.WorkspaceId,
                    WorkspacePermission.CancelAnyInvestigation,
                    cancellationToken
                );
                if (anyAccess is Error anyAccessError)
                {
                    return anyAccessError;
                }
            }

            bool firstRequest = investigation.CancellationRequestedAt is null;
            Result requested = investigation.RequestCancellation(this._timeProvider.GetUtcNow());
            if (requested is Error error)
            {
                return error;
            }

            if (firstRequest)
            {
                this._audit.Add(new AuditEntry(AuditActorType.User, "Investigation.Cancelled", AuditOutcome.Success)
                {
                    WorkspaceId = investigation.WorkspaceId,
                    ActorUserId = this._currentUser.UserId,
                    ResourceType = "Investigation",
                    ResourceId = investigation.Id,
                });
            }

            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return InvestigationDetails.FromInvestigation(investigation);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }
}
