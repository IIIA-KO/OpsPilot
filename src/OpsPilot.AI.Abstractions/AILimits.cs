using OpsPilot.Domain.AIProviders;

namespace OpsPilot.AI.Abstractions;

// What the operator allows. Each workspace chooses its own values below these.
public sealed class AILimits
{
    public const string SectionName = "AiLimits";

    public int MaximumTimeoutSeconds { get; init; } = 300;

    public int MaximumInputTokens { get; init; } = 200_000;

    public int MaximumOutputTokens { get; init; } = 32_000;

    public int MaximumConcurrentRequests { get; init; } = 3;

    public int MaximumResponseBytes { get; init; } = 2_097_152;

    public int MaximumProvidersPerWorkspace { get; init; } = 10;

    public int MaximumAnalysesPerInvestigation { get; init; } = 10;

    public int ConnectionTestTimeoutSeconds { get; init; } = 30;

    public AIProviderLimits PerProvider =>
        AIProviderLimits.Of(this.MaximumTimeoutSeconds, this.MaximumInputTokens, this.MaximumOutputTokens);

    public bool IsValid =>
        this is
        {
            MaximumTimeoutSeconds: >= AIProviderLimits.MinimumTimeoutSeconds and <= 3600,
            MaximumInputTokens: >= AIProviderLimits.MinimumInputTokens and <= 1_000_000,
            MaximumOutputTokens: >= AIProviderLimits.MinimumOutputTokens and <= 200_000,
            MaximumConcurrentRequests: >= 1 and <= 100,
            MaximumResponseBytes: >= 65_536 and <= 104_857_600,
            MaximumProvidersPerWorkspace: >= 1 and <= 100,
            MaximumAnalysesPerInvestigation: >= 1 and <= 100,
            ConnectionTestTimeoutSeconds: >= 1 and <= 120,
        };
}
