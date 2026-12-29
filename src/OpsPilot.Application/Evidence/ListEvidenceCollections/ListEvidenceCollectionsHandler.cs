using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Evidence;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Evidence.ListEvidenceCollections;

public sealed record EvidenceCollectionDetails(
    Guid IntegrationId,
    string Source,
    EvidenceSignal Signal,
    CollectionOutcome Outcome,
    string? ErrorCode,
    string? ErrorMessage,
    int ItemCount,
    int WithheldCount,
    bool IsTruncated,
    DateTimeOffset CollectedAt
);

public sealed record EvidenceCollectionList(IReadOnlyList<EvidenceCollectionDetails> Items);

public sealed class ListEvidenceCollectionsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _investigations;
    private readonly IEvidenceRepository _evidence;

    public ListEvidenceCollectionsHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository investigations,
        IEvidenceRepository evidence
    )
    {
        this._authorization = authorization;
        this._investigations = investigations;
        this._evidence = evidence;
    }

    public async Task<Result<EvidenceCollectionList>> HandleAsync(ListEvidenceCollectionsQuery query, CancellationToken cancellationToken)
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

        IReadOnlyList<EvidenceCollection> collections =
            await this._evidence.ListCollectionsAsync(query.WorkspaceId, query.InvestigationId, cancellationToken);

        return new EvidenceCollectionList([
            .. collections.Select(x => new EvidenceCollectionDetails(
                x.IntegrationId,
                x.Source,
                x.Signal,
                x.Outcome,
                x.ErrorCode,
                x.ErrorMessage,
                x.ItemCount,
                x.WithheldCount,
                x.IsTruncated,
                x.CollectedAt
            )),
        ]);
    }
}
