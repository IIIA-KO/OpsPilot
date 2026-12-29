namespace OpsPilot.Application.Analysis;

public sealed record AISettings(bool AnalysisEnabled, Guid? DefaultProviderId, bool EvidenceRequestsEnabled = false);
