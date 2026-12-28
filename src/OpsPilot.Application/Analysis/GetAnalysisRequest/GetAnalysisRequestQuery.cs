namespace OpsPilot.Application.Analysis.GetAnalysisRequest;

public sealed record GetAnalysisRequestQuery(Guid WorkspaceId, Guid InvestigationId, Guid RequestId);
