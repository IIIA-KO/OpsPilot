namespace OpsPilot.Application.Analysis.GetAnalysis;

// Without a version: the main result.
public sealed record GetAnalysisQuery(Guid WorkspaceId, Guid InvestigationId, int? Version = null);
