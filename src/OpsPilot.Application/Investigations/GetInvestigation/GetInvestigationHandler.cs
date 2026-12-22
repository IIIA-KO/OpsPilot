using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.GetInvestigation;

public sealed class GetInvestigationHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _repository;

    public GetInvestigationHandler(WorkspaceAuthorization authorization, IInvestigationRepository repository)
    {
        this._authorization = authorization;
        this._repository = repository;
    }

    public async Task<Result<InvestigationDetails>> HandleAsync(
        GetInvestigationQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        Result access = await this._authorization.AuthorizeAsync(
            query.WorkspaceId,
            WorkspacePermission.ViewInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        Investigation? investigation = await this._repository.GetAsync(
            query.WorkspaceId,
            query.InvestigationId,
            cancellationToken
        );

        return investigation is null ? InvestigationErrors.NotFound : InvestigationDetails.FromInvestigation(investigation);
    }
}
