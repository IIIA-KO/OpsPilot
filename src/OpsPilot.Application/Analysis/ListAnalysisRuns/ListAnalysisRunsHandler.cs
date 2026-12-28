using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis.ListAnalysisRuns;

public sealed class ListAnalysisRunsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _investigations;
    private readonly IAnalysisRepository _analyses;

    public ListAnalysisRunsHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository investigations,
        IAnalysisRepository analyses
    )
    {
        this._authorization = authorization;
        this._investigations = investigations;
        this._analyses = analyses;
    }

    public async Task<Result<AnalysisRunList>> HandleAsync(ListAnalysisRunsQuery query, CancellationToken cancellationToken)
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

        IReadOnlyList<AnalysisRun> runs =
            await this._analyses.ListRunsAsync(query.WorkspaceId, query.InvestigationId, cancellationToken);

        return new AnalysisRunList([.. runs.Select(AnalysisRunDetails.FromRun)]);
    }
}
