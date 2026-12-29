namespace OpsPilot.Domain.Analysis;

public static class AnalysisErrors
{
    public static readonly Error NotConfigured = Error.Problem(
        "Analysis.NotConfigured",
        "The evidence was collected, but the workspace has no default AI provider. An Owner or Admin can choose one, then retry."
    );

    public static readonly Error NotEnabled = Error.Problem(
        "Analysis.NotEnabled",
        "The evidence was collected, but AI analysis is not enabled for this workspace. An Owner or Admin can enable it, then retry."
    );

    public static readonly Error NotConsented = Error.Problem(
        "Analysis.NotConsented",
        "The workspace has not agreed to send evidence to this AI provider. An Owner or Admin can agree, then try again."
    );

    public static readonly Error ProviderDeleted = Error.Problem(
        "Analysis.ProviderDeleted",
        "The AI provider of this analysis was deleted."
    );

    public static readonly Error ProviderChanged = Error.Problem(
        "Analysis.ProviderChanged",
        "The address of the AI provider changed during the analysis, so nothing more was sent."
    );

    public static readonly Error ApiKeyUnavailable = Error.Problem(
        "Analysis.ApiKeyUnavailable",
        "The API key of the AI provider cannot be read. An Owner or Admin can enter it again."
    );

    public static readonly Error NoEvidence = Error.Problem(
        "Analysis.NoEvidence",
        "The selected integrations returned no evidence for this time range, so there is nothing to analyze."
    );

    public static readonly Error ContextTooSmall = Error.Problem(
        "Analysis.ContextTooSmall",
        "The configured AI input limit is too small for the evidence of this investigation."
    );

    public static readonly Error InvalidOutput = Error.Problem(
        "Analysis.InvalidOutput",
        "The AI provider did not return a valid analysis, even after one correction."
    );

    public static readonly Error Truncated = Error.Problem(
        "Analysis.Truncated",
        "The analysis did not fit in the configured AI output limit."
    );

    public static readonly Error Refused = Error.Problem(
        "Analysis.Refused",
        "The AI provider refused to analyze this evidence."
    );

    public static readonly Error NotAvailable = Error.Conflict(
        "Analysis.NotAvailable",
        "The investigation has no analysis."
    );

    public static readonly Error RequestNotFound =
        Error.NotFound("Analysis.RequestNotFound", "The AI request does not exist.");

    public static readonly Error SettingsRequired =
        Error.Validation("Analysis.SettingsRequired", "Send analysisEnabled, defaultProviderId or evidenceRequestsEnabled.");

    public static readonly Error ProviderRequired =
        Error.Validation("Analysis.ProviderRequired", "Choose the AI provider for the analysis.");

    public static readonly Error VersionRequired =
        Error.Validation("Analysis.VersionRequired", "Choose the version of the result.");

    public static readonly Error ResultNotFound =
        Error.NotFound("Analysis.ResultNotFound", "The investigation has no result with this version.");

    public static readonly Error NotCompleted = Error.Conflict(
        "Analysis.NotCompleted",
        "Only a completed investigation can be analyzed again. Retry a failed one instead."
    );

    public static readonly Error Disabled =
        Error.Conflict("Analysis.Disabled", "AI analysis is not enabled for this workspace.");

    public static readonly Error ConsentMissing = Error.Conflict(
        "Analysis.ConsentMissing",
        "The workspace has not agreed to send evidence to this AI provider."
    );

    public static readonly Error EvidenceRemoved = Error.Conflict(
        "Analysis.EvidenceRemoved",
        "The evidence of this investigation is gone, so it cannot be analyzed again."
    );

    public static readonly Error RunInProgress =
        Error.Conflict("Analysis.RunInProgress", "Another analysis of this investigation is still running.");

    public static readonly Error RunFinished =
        Error.Conflict("Analysis.RunFinished", "The analysis has already finished.");

    public static Error LimitReached(int maximum) =>
        Error.Conflict("Analysis.LimitReached", $"An investigation can be analyzed at most {maximum} times.");
}
