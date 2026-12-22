namespace OpsPilot.Application.Investigations.RetryInvestigation;

public sealed record RetryInvestigationCommand(Guid WorkspaceId, Guid InvestigationId);
