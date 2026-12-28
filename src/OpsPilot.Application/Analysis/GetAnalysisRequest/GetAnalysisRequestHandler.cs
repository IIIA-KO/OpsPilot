using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Analysis.GetAnalysisRequest;

public sealed class GetAnalysisRequestHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IAnalysisRepository _analyses;

    public GetAnalysisRequestHandler(
        WorkspaceAuthorization authorization,
        IAnalysisRepository analyses
    )
    {
        this._authorization = authorization;
        this._analyses = analyses;
    }

    public async Task<Result<AnalysisRequestDetails>> HandleAsync(GetAnalysisRequestQuery query, CancellationToken cancellationToken)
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

        AnalysisRequest? request = await this._analyses.GetRequestAsync(
            query.WorkspaceId,
            query.InvestigationId,
            query.RequestId,
            cancellationToken
        );

        return request is null ? AnalysisErrors.RequestNotFound : AnalysisRequestDetails.FromRequest(request);
    }
}
