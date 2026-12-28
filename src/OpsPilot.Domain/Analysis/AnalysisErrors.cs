namespace OpsPilot.Domain.Analysis;

public static class AnalysisErrors
{
    public static readonly Error NotConfigured = Error.Problem(
        "Analysis.NotConfigured",
        "The evidence was collected, but no AI provider is configured on this server. Ask the operator to set one up, then retry."
    );

    public static readonly Error NotEnabled = Error.Problem(
        "Analysis.NotEnabled",
        "The evidence was collected, but AI analysis is not enabled for this workspace. An Owner or Admin can enable it, then retry."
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

    public static readonly Error EnabledRequired =
        Error.Validation("Analysis.EnabledRequired", "Say whether AI analysis is enabled.");
}
