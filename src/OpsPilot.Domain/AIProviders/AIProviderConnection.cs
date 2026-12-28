namespace OpsPilot.Domain.AIProviders;

public sealed class AIProviderConnection
{
    public const int NameMaxLength = 150;
    public const int ModelMaxLength = 200;
    public const int ApiKeyMaxLength = 8192;

    private byte[]? _encryptedApiKey;
    private string? _encryptionKeyVersion;

    private AIProviderConnection()
    {
        this.Name = string.Empty;
        this.BaseUrl = string.Empty;
        this.Model = string.Empty;
        this.Limits = null!;
    }

    private AIProviderConnection(
        Guid workspaceId,
        string name,
        AIProviderKind kind,
        HttpEndpoint endpoint,
        string model,
        AIProviderLimits limits,
        DateTimeOffset now
    )
    {
        this.Id = Guid.CreateVersion7(now);
        this.WorkspaceId = workspaceId;
        this.Name = name;
        this.Kind = kind;
        this.BaseUrl = endpoint.Value;
        this.Model = model;
        this.Limits = limits;
        this.CreatedAt = now;
        this.UpdatedAt = now;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public string Name { get; private set; }

    public AIProviderKind Kind { get; }

    public string BaseUrl { get; private set; }

    public string Model { get; private set; }

    public AIProviderLimits Limits { get; private set; }

    public DateTimeOffset? ConsentedAt { get; private set; }

    public Guid? ConsentedByUserId { get; private set; }

    public DateTimeOffset? LastValidatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public bool HasConsent => this.ConsentedAt is not null;

    public ProtectedCredentials? ApiKey =>
        this._encryptedApiKey is { } ciphertext && this._encryptionKeyVersion is { } keyVersion
            ? new ProtectedCredentials(ciphertext, keyVersion)
            : null;

    public static Result<AIProviderConnection> Create(
        Guid workspaceId,
        string? name,
        AIProviderKind kind,
        HttpEndpoint endpoint,
        string? model,
        AIProviderLimits limits,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(limits);

        return (ValidateName(name), ValidateModel(model)) switch
        {
            (string validName, string validModel) =>
                new AIProviderConnection(workspaceId, validName, kind, endpoint, validModel, limits, now),
            (Error error, _) => error,
            (_, Error error) => error,
            _ => throw new InvalidOperationException(),
        };
    }

    public static Result<string> ValidateName(string? name)
    {
        string trimmed = name?.Trim() ?? string.Empty;

        return trimmed switch
        {
            { Length: 0 } => AIProviderConnectionErrors.NameRequired,
            { Length: > NameMaxLength } => AIProviderConnectionErrors.NameTooLong,
            _ when trimmed.Any(char.IsControl) => AIProviderConnectionErrors.InvalidName,
            _ => trimmed,
        };
    }

    public static Result<string> ValidateModel(string? model)
    {
        string trimmed = model?.Trim() ?? string.Empty;

        return trimmed.Length is 0 or > ModelMaxLength || trimmed.Any(char.IsControl)
            ? AIProviderConnectionErrors.InvalidModel
            : trimmed;
    }

    public void SetApiKey(ProtectedCredentials apiKey, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(apiKey);

        this._encryptedApiKey = apiKey.Ciphertext;
        this._encryptionKeyVersion = apiKey.KeyVersion;
        this.LastValidatedAt = null;
        this.UpdatedAt = now;
    }

    // Without a new key the old one stays, which is possible only while it goes to the same server.
    public Result Update(
        string? name,
        HttpEndpoint endpoint,
        string? model,
        AIProviderLimits limits,
        ProtectedCredentials? apiKey,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(limits);

        Result<string> validName = ValidateName(name);
        if (validName is Error nameError)
        {
            return nameError;
        }

        Result<string> validModel = ValidateModel(model);
        if (validModel is Error modelError)
        {
            return modelError;
        }

        if (apiKey is null && this.ApiKey is not null && !this.IsSameServer(endpoint))
        {
            return AIProviderConnectionErrors.ApiKeyRequiredAgain;
        }

        if (!string.Equals(this.BaseUrl, endpoint.Value, StringComparison.Ordinal))
        {
            this.BaseUrl = endpoint.Value;
            this.WithdrawConsent(now);
            this.LastValidatedAt = null;
        }

        string newModel = (string)validModel.Value!;
        if (!string.Equals(this.Model, newModel, StringComparison.Ordinal))
        {
            this.Model = newModel;
            this.LastValidatedAt = null;
        }

        this.Name = (string)validName.Value!;
        this.Limits = limits;
        this.UpdatedAt = now;
        if (apiKey is not null)
        {
            this.SetApiKey(apiKey, now);
        }

        return new Success();
    }

    public bool GrantConsent(Guid userId, DateTimeOffset now)
    {
        if (this.HasConsent)
        {
            return false;
        }

        this.ConsentedAt = now;
        this.ConsentedByUserId = userId;
        this.UpdatedAt = now;

        return true;
    }

    public bool WithdrawConsent(DateTimeOffset now)
    {
        if (!this.HasConsent)
        {
            return false;
        }

        this.ConsentedAt = null;
        this.ConsentedByUserId = null;
        this.UpdatedAt = now;

        return true;
    }

    public void RecordTest(bool succeeded, DateTimeOffset now)
    {
        this.LastValidatedAt = succeeded ? now : null;
        this.UpdatedAt = now;
    }

    // The row stays, because results and jobs refer to it.
    public void MarkDeleted(DateTimeOffset now)
    {
        this._encryptedApiKey = null;
        this._encryptionKeyVersion = null;
        this.WithdrawConsent(now);
        this.LastValidatedAt = null;
        this.UpdatedAt = now;
        this.DeletedAt = now;
    }

    private bool IsSameServer(HttpEndpoint endpoint) =>
        HttpEndpoint.Create(this.BaseUrl, AIProviderConnectionErrors.InvalidBaseUrl) is HttpEndpoint current
        && current.HasSameOrigin(endpoint);
}
