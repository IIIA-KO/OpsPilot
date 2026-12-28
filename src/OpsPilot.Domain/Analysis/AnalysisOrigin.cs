namespace OpsPilot.Domain.Analysis;

public sealed record AnalysisOrigin
{
    public const int ProviderMaxLength = 50;
    public const int ModelMaxLength = 200;
    public const int PromptVersionMaxLength = 100;
    public const int ConnectionNameMaxLength = 150;

    public AnalysisOrigin(
        string provider,
        string model,
        string promptVersion,
        Guid? connectionId = null,
        string? connectionName = null
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(promptVersion);

        this.Provider = StorableText.Cut(provider, ProviderMaxLength);
        this.Model = StorableText.Cut(model, ModelMaxLength);
        this.PromptVersion = StorableText.Cut(promptVersion, PromptVersionMaxLength);
        this.ConnectionId = connectionId;
        this.ConnectionName = connectionName is null ? null : StorableText.Cut(connectionName, ConnectionNameMaxLength);
    }

    public string Provider { get; }

    public string Model { get; }

    public string PromptVersion { get; }

    // Null for results from before a workspace had its own providers.
    public Guid? ConnectionId { get; }

    // A copy, because the provider can be renamed or deleted later.
    public string? ConnectionName { get; }
}
