using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Evidence.ListEvidenceRequests;

public sealed record EvidenceRequestList(IReadOnlyList<EvidenceRequest> Items);

public sealed class ListEvidenceRequestsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _investigations;
    private readonly IEvidenceRepository _evidence;

    public ListEvidenceRequestsHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository investigations,
        IEvidenceRepository evidence
    )
    {
        this._authorization = authorization;
        this._investigations = investigations;
        this._evidence = evidence;
    }

    public async Task<Result<EvidenceRequestList>> HandleAsync(ListEvidenceRequestsQuery query, CancellationToken cancellationToken)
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

        return new EvidenceRequestList(
            await this._evidence.ListRequestsAsync(query.WorkspaceId, query.InvestigationId, cancellationToken)
        );
    }
}
