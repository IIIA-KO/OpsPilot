using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;

namespace OpsPilot.Application.Evidence.GetEvidence;

public sealed class GetEvidenceHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IEvidenceRepository _evidence;

    public GetEvidenceHandler(
        WorkspaceAuthorization authorization,
        IEvidenceRepository evidence
    )
    {
        this._authorization = authorization;
        this._evidence = evidence;
    }

    public async Task<Result<EvidenceSummary>> HandleAsync(GetEvidenceQuery query, CancellationToken cancellationToken)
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

        return await this._evidence.GetItemAsync(
            query.WorkspaceId,
            query.InvestigationId,
            query.EvidenceId,
            cancellationToken
        ) is { } item
            ? EvidenceSummary.FromItem(item)
            : EvidenceErrors.NotFound;
    }
}
