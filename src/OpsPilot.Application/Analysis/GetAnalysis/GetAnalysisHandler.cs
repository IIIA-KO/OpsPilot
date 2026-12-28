using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis.GetAnalysis;

public sealed class GetAnalysisHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _investigations;
    private readonly IAnalysisRepository _analyses;

    public GetAnalysisHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository investigations,
        IAnalysisRepository analyses
    )
    {
        this._authorization = authorization;
        this._investigations = investigations;
        this._analyses = analyses;
    }

    public async Task<Result<AnalysisDetails>> HandleAsync(GetAnalysisQuery query, CancellationToken cancellationToken)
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

        Investigation? investigation = await this._investigations.GetAsync(
            query.WorkspaceId,
            query.InvestigationId,
            cancellationToken
        );
        if (investigation is null)
        {
            return InvestigationErrors.NotFound;
        }

        InvestigationResult? result = await this._analyses.GetResultAsync(
            query.WorkspaceId,
            query.InvestigationId,
            query.Version ?? investigation.MainResultVersion,
            cancellationToken
        );
        if (result is not null)
        {
            return AnalysisDetails.FromResult(result);
        }

        return query.Version is null ? AnalysisErrors.NotAvailable : AnalysisErrors.ResultNotFound;
    }
}
