namespace OpsPilot.Domain.Analysis;

public sealed record AnalysisOrigin
{
    public const int ProviderMaxLength = 50;
    public const int ModelMaxLength = 200;
    public const int PromptVersionMaxLength = 100;

    public AnalysisOrigin(string provider, string model, string promptVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(promptVersion);

        this.Provider = StorableText.Cut(provider, ProviderMaxLength);
        this.Model = StorableText.Cut(model, ModelMaxLength);
        this.PromptVersion = StorableText.Cut(promptVersion, PromptVersionMaxLength);
    }

    public string Provider { get; }

    public string Model { get; }

    public string PromptVersion { get; }
}
