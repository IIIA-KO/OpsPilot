using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis.ListAnalysisResults;

public sealed class ListAnalysisResultsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _investigations;
    private readonly IAnalysisRepository _analyses;

    public ListAnalysisResultsHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository investigations,
        IAnalysisRepository analyses
    )
    {
        this._authorization = authorization;
        this._investigations = investigations;
        this._analyses = analyses;
    }

    public async Task<Result<AnalysisResultList>> HandleAsync(ListAnalysisResultsQuery query, CancellationToken cancellationToken)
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

        IReadOnlyList<InvestigationResult> results =
            await this._analyses.ListResultsAsync(query.WorkspaceId, query.InvestigationId, cancellationToken);

        return new AnalysisResultList(
            investigation.MainResultVersion ?? (results is [{ Version: int first }, ..] ? first : null),
            [.. results.Select(AnalysisDetails.FromResult)]
        );
    }
}
