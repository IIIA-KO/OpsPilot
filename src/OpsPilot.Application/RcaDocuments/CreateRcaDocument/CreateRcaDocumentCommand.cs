namespace OpsPilot.Application.RcaDocuments.CreateRcaDocument;

// Without a version the document starts from the main result. A revision replaces the existing text.
public sealed record CreateRcaDocumentCommand(Guid WorkspaceId, Guid InvestigationId, int? ResultVersion, int? ReplacedRevision);
