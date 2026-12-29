using OpsPilot.Domain;
using OpsPilot.Domain.RcaDocuments;

namespace OpsPilot.Application.RcaDocuments.UpdateRcaDocument;

public sealed record UpdateRcaDocumentCommand(
    Guid WorkspaceId,
    Guid InvestigationId,
    int? Revision,
    Result<RcaSections> Sections
);
