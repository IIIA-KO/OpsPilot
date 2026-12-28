namespace OpsPilot.Application.Analysis.ChooseMainResult;

public sealed record ChooseMainResultCommand(Guid WorkspaceId, Guid InvestigationId, int? Version);
