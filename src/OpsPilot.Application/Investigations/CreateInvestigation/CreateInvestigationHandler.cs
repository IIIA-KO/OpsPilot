using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.CreateInvestigation;

public sealed class CreateInvestigationHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _repository;
    private readonly InvestigationOptions _options;
    private readonly TimeProvider _timeProvider;

    public CreateInvestigationHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IInvestigationRepository repository,
        InvestigationOptions options,
        TimeProvider timeProvider
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._repository = repository;
        this._options = options;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<InvestigationDetails>> HandleAsync(
        CreateInvestigationCommand command,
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

        Result<Investigation> created = Investigation.Create(
            command.WorkspaceId,
            this._currentUser.UserId,
            command.Title,
            command.Description,
            command.From,
            command.To,
            TimeSpan.FromHours(this._options.MaximumTimeRangeHours),
            this._timeProvider.GetUtcNow()
        );

        return created switch
        {
            Investigation investigation => await this.SaveAsync(investigation, cancellationToken),
            Error error => error,
        };
    }

    private async Task<Result<InvestigationDetails>> SaveAsync(
        Investigation investigation,
        CancellationToken cancellationToken
    )
    {
        await this._repository.AddAsync(investigation, cancellationToken);

        return InvestigationDetails.FromInvestigation(investigation);
    }
}
