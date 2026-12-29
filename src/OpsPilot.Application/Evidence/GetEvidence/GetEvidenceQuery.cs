namespace OpsPilot.Application.Evidence.GetEvidence;

public sealed record GetEvidenceQuery(Guid WorkspaceId, Guid InvestigationId, Guid EvidenceId);
