using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments.GetRcaDocument;

public sealed class GetRcaDocumentHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IInvestigationRepository _investigations;
    private readonly IRcaDocumentRepository _documents;
    private readonly RcaDocumentAccess _access;

    public GetRcaDocumentHandler(
        WorkspaceAuthorization authorization,
        IInvestigationRepository investigations,
        IRcaDocumentRepository documents,
        RcaDocumentAccess access
    )
    {
        this._authorization = authorization;
        this._investigations = investigations;
        this._documents = documents;
        this._access = access;
    }

    public async Task<Result<RcaDocumentDetails>> HandleAsync(GetRcaDocumentQuery query, CancellationToken cancellationToken)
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

        RcaDocument? document = await this._documents.GetAsync(query.WorkspaceId, query.InvestigationId, cancellationToken);
        if (document is null)
        {
            return RcaDocumentErrors.NotFound;
        }

        return await this._access.DescribeAsync(document, cancellationToken);
    }
}
