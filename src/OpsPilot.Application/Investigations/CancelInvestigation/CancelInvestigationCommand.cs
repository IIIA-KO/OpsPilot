namespace OpsPilot.Application.Investigations.CancelInvestigation;

public sealed record CancelInvestigationCommand(Guid WorkspaceId, Guid InvestigationId);
