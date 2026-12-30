namespace OpsPilot.Api.RateLimiting;

internal sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    public FixedWindowLimit InvestigationCreation { get; init; } = new();

    public FixedWindowLimit InvestigationCancellation { get; init; } = new() { PermitLimit = 30 };

    public FixedWindowLimit IntegrationManagement { get; init; } = new() { PermitLimit = 30 };

    public FixedWindowLimit AISettings { get; init; } = new();

    public FixedWindowLimit AIProviderManagement { get; init; } = new() { PermitLimit = 30 };

    public FixedWindowLimit AIProviderTest { get; init; } = new();

    public FixedWindowLimit AnalysisRun { get; init; } = new();

    public FixedWindowLimit RcaDocument { get; init; } = new() { PermitLimit = 30 };

    public FixedWindowLimit IntegrationTest { get; init; } = new();

    public FixedWindowLimit Authentication { get; init; } = new();

    public FixedWindowLimit WorkspaceManagement { get; init; } = new() { PermitLimit = 30 };

    public FixedWindowLimit Invitation { get; init; } = new() { PermitLimit = 20 };

    public FixedWindowLimit SetupStatus { get; init; } = new() { PermitLimit = 60 };

    // These are counted per address: all visitors of the demo are one user.
    public FixedWindowLimit Demo { get; init; } = new();

    public FixedWindowLimit DemoState { get; init; } = new() { PermitLimit = 120 };

    public FixedWindowLimit DemoRequests { get; init; } = new() { PermitLimit = 600 };
}

internal sealed class FixedWindowLimit
{
    public int PermitLimit { get; init; } = 10;

    public int WindowSeconds { get; init; } = 60;

    public int QueueLimit { get; init; }
}
