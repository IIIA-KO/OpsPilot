using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments.UpdateRcaDocument;

public sealed class UpdateRcaDocumentHandler
{
    private readonly RcaDocumentAccess _access;
    private readonly ICurrentUser _currentUser;
    private readonly IRcaDocumentRepository _documents;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public UpdateRcaDocumentHandler(
        RcaDocumentAccess access,
        ICurrentUser currentUser,
        IRcaDocumentRepository documents,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider
    )
    {
        this._access = access;
        this._currentUser = currentUser;
        this._documents = documents;
        this._unitOfWork = unitOfWork;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<RcaDocumentDetails>> HandleAsync(
        UpdateRcaDocumentCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result<Investigation> access = await this._access.AuthorizeEditingAsync(
            command.WorkspaceId,
            command.InvestigationId,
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

        if (command.Sections is not RcaSections sections)
        {
            return command.Sections is Error error ? error : RcaDocumentErrors.InvalidText;
        }

        RcaDocument? document = await this._documents.GetAsync(command.WorkspaceId, command.InvestigationId, cancellationToken);
        if (document is null)
        {
            return RcaDocumentErrors.NotFound;
        }

        bool wasApproved = document.Status == RcaDocumentStatus.Approved;
        if (document.Edit(sections, revision, this._currentUser.UserId, this._timeProvider.GetUtcNow()) is Error editError)
        {
            return editError;
        }

        if (document.Revision != revision)
        {
            this._access.Audit(wasApproved ? "RcaDocument.ApprovalRemoved" : "RcaDocument.Updated", document);
        }

        if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Conflict)
        {
            return RcaDocumentErrors.Changed;
        }

        return await this._access.DescribeAsync(document, cancellationToken);
    }
}
