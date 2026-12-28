using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis.ListAnalysisRequests;

public sealed class ListAnalysisRequestsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _investigations;
    private readonly IAnalysisRepository _analyses;

    public ListAnalysisRequestsHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository investigations,
        IAnalysisRepository analyses
    )
    {
        this._authorization = authorization;
        this._investigations = investigations;
        this._analyses = analyses;
    }

    public async Task<Result<AnalysisRequestList>> HandleAsync(ListAnalysisRequestsQuery query, CancellationToken cancellationToken)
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

        if (await this._investigations.GetAsync(query.WorkspaceId, query.InvestigationId, cancellationToken) is null)
        {
            return InvestigationErrors.NotFound;
        }

        return new AnalysisRequestList(
            await this._analyses.ListRequestsAsync(query.WorkspaceId, query.InvestigationId, cancellationToken)
        );
    }
}
