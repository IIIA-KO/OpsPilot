using System.Globalization;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments;

public sealed class RcaDocumentAccess
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _investigations;
    private readonly IRcaDocumentRepository _documents;
    private readonly IAuditWriter _audit;

    public RcaDocumentAccess(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IInvestigationRepository investigations,
        IRcaDocumentRepository documents,
        IAuditWriter audit
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._investigations = investigations;
        this._documents = documents;
        this._audit = audit;
    }

    // Members edit the document of their own investigations; Owners and Admins edit any.
    internal async Task<Result<Investigation>> AuthorizeEditingAsync(
        Guid workspaceId,
        Guid investigationId,
        CancellationToken cancellationToken
    )
    {
        Result access = await this._authorization.AuthorizeAsync(
            workspaceId,
            WorkspacePermission.EditRcaDocuments,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        Investigation? investigation = await this._investigations.GetAsync(workspaceId, investigationId, cancellationToken);
        if (investigation is null)
        {
            return InvestigationErrors.NotFound;
        }

        if (investigation.CreatedByUserId != this._currentUser.UserId)
        {
            Result anyAccess = await this._authorization.AuthorizeAsync(
                workspaceId,
                WorkspacePermission.EditAnyRcaDocument,
                cancellationToken
            );
            if (anyAccess is Error anyAccessError)
            {
                return anyAccessError;
            }
        }

        return investigation;
    }

    internal void Audit(string action, RcaDocument document)
    {
        this._audit.Add(new AuditEntry(AuditActorType.User, action, AuditOutcome.Success)
        {
            WorkspaceId = document.WorkspaceId,
            ActorUserId = this._currentUser.UserId,
            ResourceType = "RcaDocument",
            ResourceId = document.Id,
            Metadata = new Dictionary<string, string>
            {
                ["investigationId"] = document.InvestigationId.ToString(),
                ["revision"] = document.Revision.ToString(CultureInfo.InvariantCulture),
            },
        });
    }

    internal async Task<RcaDocumentDetails> DescribeAsync(RcaDocument document, CancellationToken cancellationToken)
    {
        Guid[] userIds = document.ApprovedByUserId is { } approver
            ? [document.UpdatedByUserId, approver]
            : [document.UpdatedByUserId];
        IReadOnlyDictionary<Guid, string> names = await this._documents.GetUserNamesAsync(userIds, cancellationToken);

        return new RcaDocumentDetails(
            document.InvestigationId,
            document.ResultVersion,
            document.Status,
            document.Revision,
            document.Sections,
            document.CreatedAt,
            document.UpdatedAt,
            names.GetValueOrDefault(document.UpdatedByUserId),
            document.ApprovedAt,
            document.ApprovedByUserId is { } id ? names.GetValueOrDefault(id) : null
        );
    }
}
