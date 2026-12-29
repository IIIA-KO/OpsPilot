using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments.ApproveRcaDocument;

public sealed class ApproveRcaDocumentHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly RcaDocumentAccess _access;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _investigations;
    private readonly IRcaDocumentRepository _documents;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public ApproveRcaDocumentHandler(
        WorkspaceAuthorization authorization,
        RcaDocumentAccess access,
        ICurrentUser currentUser,
        IInvestigationRepository investigations,
        IRcaDocumentRepository documents,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider
    )
    {
        this._authorization = authorization;
        this._access = access;
        this._currentUser = currentUser;
        this._investigations = investigations;
        this._documents = documents;
        this._unitOfWork = unitOfWork;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<RcaDocumentDetails>> HandleAsync(
        ApproveRcaDocumentCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._authorization.AuthorizeAsync(
            command.WorkspaceId,
            WorkspacePermission.ApproveRcaDocuments,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        if (command.Revision is not { } revision)
        {
            return RcaDocumentErrors.RevisionRequired;
        }

        if (await this._investigations.GetAsync(command.WorkspaceId, command.InvestigationId, cancellationToken) is null)
        {
            return InvestigationErrors.NotFound;
        }

        RcaDocument? document = await this._documents.GetAsync(command.WorkspaceId, command.InvestigationId, cancellationToken);
        if (document is null)
        {
            return RcaDocumentErrors.NotFound;
        }

        if (document.Approve(revision, this._currentUser.UserId, this._timeProvider.GetUtcNow()) is Error error)
        {
            return error;
        }

        if (document.Revision != revision)
        {
            this._access.Audit("RcaDocument.Approved", document);
        }

        if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Conflict)
        {
            return RcaDocumentErrors.Changed;
        }

        return await this._access.DescribeAsync(document, cancellationToken);
    }
}
