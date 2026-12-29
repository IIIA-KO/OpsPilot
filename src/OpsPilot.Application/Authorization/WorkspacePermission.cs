namespace OpsPilot.Application.Authorization;

public enum WorkspacePermission
{
    ViewInvestigations = 0,
    CreateInvestigations = 1,
    CancelInvestigations = 2,
    CancelAnyInvestigation = 3,
    ViewIntegrations = 4,
    ManageIntegrations = 5,
    ManageAISettings = 6,
    EditRcaDocuments = 7,
    EditAnyRcaDocument = 8,
    ApproveRcaDocuments = 9,
    ViewWorkspace = 10,
    ManageWorkspace = 11,
    ManageMembers = 12,
    ViewAuditEvents = 13,
}
