namespace OpsPilot.Application.Analysis.ChangeAISettings;

// A value that is missing stays as it is.
public sealed record ChangeAISettingsCommand(
    Guid WorkspaceId,
    bool? AnalysisEnabled,
    Guid? DefaultProviderId,
    bool? EvidenceRequestsEnabled = null
);
