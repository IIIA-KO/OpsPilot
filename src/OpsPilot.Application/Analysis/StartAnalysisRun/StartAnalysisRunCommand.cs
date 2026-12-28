namespace OpsPilot.Application.Analysis.StartAnalysisRun;

public sealed record StartAnalysisRunCommand(Guid WorkspaceId, Guid InvestigationId, Guid? ProviderId);
