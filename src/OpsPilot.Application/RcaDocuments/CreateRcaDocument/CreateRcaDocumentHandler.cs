using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Security;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments.CreateRcaDocument;

public sealed class CreateRcaDocumentHandler
{
    private readonly RcaDocumentAccess _access;
    private readonly ICurrentUser _currentUser;
    private readonly IAnalysisRepository _analyses;
    private readonly IEvidenceRepository _evidence;
    private readonly IRcaDocumentRepository _documents;
    private readonly IUnitOfWork _unitOfWork;
    private readonly SensitiveDataRedactor _redactor;
    private readonly TimeProvider _timeProvider;

    public CreateRcaDocumentHandler(
        RcaDocumentAccess access,
        ICurrentUser currentUser,
        IAnalysisRepository analyses,
        IEvidenceRepository evidence,
        IRcaDocumentRepository documents,
        IUnitOfWork unitOfWork,
        SensitiveDataRedactor redactor,
        TimeProvider timeProvider
    )
    {
        this._access = access;
        this._currentUser = currentUser;
        this._analyses = analyses;
        this._evidence = evidence;
        this._documents = documents;
        this._unitOfWork = unitOfWork;
        this._redactor = redactor;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<RcaDocumentDetails>> HandleAsync(
        CreateRcaDocumentCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result<Investigation> access = await this._access.AuthorizeEditingAsync(
            command.WorkspaceId,
            command.InvestigationId,
            cancellationToken
        );
        if (access is not Investigation investigation)
        {
            return access is Error accessError ? accessError : InvestigationErrors.NotFound;
        }

        RcaDocument? document = await this._documents.GetAsync(command.WorkspaceId, command.InvestigationId, cancellationToken);
        if (document is not null && command.ReplacedRevision is null)
        {
            return RcaDocumentErrors.AlreadyExists;
        }

        if (document is null && command.ReplacedRevision is not null)
        {
            return RcaDocumentErrors.NotFound;
        }

        InvestigationResult? result = await this._analyses.GetResultAsync(
            command.WorkspaceId,
            command.InvestigationId,
            command.ResultVersion ?? investigation.MainResultVersion,
            cancellationToken
        );
        if (result is null)
        {
            return command.ResultVersion is null ? AnalysisErrors.NotAvailable : AnalysisErrors.ResultNotFound;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        RcaSections sections = RcaSeed.From(
            AnalysisDetails.FromResult(result),
            investigation,
            await this._evidence.ListItemsAsync(command.WorkspaceId, command.InvestigationId, cancellationToken),
            this._redactor,
            now
        );
        if (document is null)
        {
            document = new RcaDocument(
                command.WorkspaceId,
                command.InvestigationId,
                result.Version,
                sections,
                this._currentUser.UserId,
                now
            );
            this._documents.Add(document);
            this._access.Audit("RcaDocument.Created", document);
        }
        else
        {
            bool wasApproved = document.Status == RcaDocumentStatus.Approved;
            if (document.StartAgain(result.Version, sections, command.ReplacedRevision!.Value, this._currentUser.UserId, now) is Error error)
            {
                return error;
            }

            this._access.Audit("RcaDocument.StartedAgain", document);
            if (wasApproved)
            {
                this._access.Audit("RcaDocument.ApprovalRemoved", document);
            }
        }

        if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Conflict)
        {
            return command.ReplacedRevision is null ? RcaDocumentErrors.AlreadyExists : RcaDocumentErrors.Changed;
        }

        return await this._access.DescribeAsync(document, cancellationToken);
    }
}
