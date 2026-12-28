namespace OpsPilot.Application.Analysis.ChangeAISettings;

public sealed record ChangeAISettingsCommand(Guid WorkspaceId, bool? AnalysisEnabled);
