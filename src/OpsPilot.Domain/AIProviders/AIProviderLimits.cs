namespace OpsPilot.Domain.AIProviders;

public sealed record AIProviderLimits
{
    public const int MinimumTimeoutSeconds = 1;
    public const int MinimumInputTokens = 12_000;
    public const int MinimumOutputTokens = 1_000;

    private AIProviderLimits()
    {
    }

    public required int TimeoutSeconds { get; init; }

    public required int MaximumInputTokens { get; init; }

    public required int MaximumOutputTokens { get; init; }

    public static AIProviderLimits Of(int timeoutSeconds, int maximumInputTokens, int maximumOutputTokens) =>
        new()
        {
            TimeoutSeconds = timeoutSeconds,
            MaximumInputTokens = maximumInputTokens,
            MaximumOutputTokens = maximumOutputTokens,
        };

    public Result<AIProviderLimits> CheckedAgainst(AIProviderLimits maximum)
    {
        ArgumentNullException.ThrowIfNull(maximum);

        List<Error> errors = [];
        if (this.TimeoutSeconds < MinimumTimeoutSeconds || this.TimeoutSeconds > maximum.TimeoutSeconds)
        {
            errors.Add(AIProviderConnectionErrors.InvalidTimeout(maximum.TimeoutSeconds));
        }

        if (this.MaximumInputTokens < MinimumInputTokens || this.MaximumInputTokens > maximum.MaximumInputTokens)
        {
            errors.Add(AIProviderConnectionErrors.InvalidInputTokens(maximum.MaximumInputTokens));
        }

        if (this.MaximumOutputTokens < MinimumOutputTokens || this.MaximumOutputTokens > maximum.MaximumOutputTokens)
        {
            errors.Add(AIProviderConnectionErrors.InvalidOutputTokens(maximum.MaximumOutputTokens));
        }

        return errors.Count > 0 ? new ValidationError([.. errors]) : this;
    }

    // The operator can lower the maximum after a provider was saved.
    public AIProviderLimits CappedAt(AIProviderLimits maximum)
    {
        ArgumentNullException.ThrowIfNull(maximum);

        return Of(
            Math.Min(this.TimeoutSeconds, maximum.TimeoutSeconds),
            Math.Min(this.MaximumInputTokens, maximum.MaximumInputTokens),
            Math.Min(this.MaximumOutputTokens, maximum.MaximumOutputTokens)
        );
    }
}
