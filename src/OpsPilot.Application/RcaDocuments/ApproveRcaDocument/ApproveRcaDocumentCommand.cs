namespace OpsPilot.Application.RcaDocuments.ApproveRcaDocument;

public sealed record ApproveRcaDocumentCommand(Guid WorkspaceId, Guid InvestigationId, int? Revision);
