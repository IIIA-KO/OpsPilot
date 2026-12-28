using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.RetryInvestigation;

public sealed class RetryInvestigationHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _repository;
    private readonly IInvestigationJobScheduler _scheduler;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public RetryInvestigationHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IInvestigationRepository repository,
        IInvestigationJobScheduler scheduler,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._repository = repository;
        this._scheduler = scheduler;
        this._unitOfWork = unitOfWork;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<InvestigationDetails>> HandleAsync(
        RetryInvestigationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._authorization.AuthorizeAsync(
            command.WorkspaceId,
            WorkspacePermission.CreateInvestigations,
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

            Result retried = investigation.Retry(this._timeProvider.GetUtcNow());
            if (retried is Error error)
            {
                return error;
            }

            this._scheduler.Schedule(investigation, this._currentUser.UserId, JobType.RunInvestigation);

            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return InvestigationDetails.FromInvestigation(investigation);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }
}
