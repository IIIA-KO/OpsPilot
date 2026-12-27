namespace OpsPilot.Domain.Integrations;

public sealed class Integration
{
    public const int NameMaxLength = 150;

    private byte[]? _encryptedCredentials;
    private string? _encryptionKeyVersion;

    private Integration()
    {
        this.Name = string.Empty;
        this.BaseUrl = string.Empty;
        this.Settings = null!;
    }

    private Integration(
        Guid id,
        Guid workspaceId,
        string name,
        IntegrationProviderType providerType,
        IntegrationEndpoint endpoint,
        IntegrationSettings settings,
        DateTimeOffset now
    )
    {
        this.Id = id;
        this.WorkspaceId = workspaceId;
        this.Name = name;
        this.ProviderType = providerType;
        this.BaseUrl = endpoint.Value;
        this.Settings = settings;
        this.Status = IntegrationStatus.Pending;
        this.CreatedAt = now;
        this.UpdatedAt = now;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public string Name { get; private set; }

    public IntegrationProviderType ProviderType { get; }

    public string BaseUrl { get; private set; }

    public IntegrationSettings Settings { get; private set; }

    public IntegrationStatus Status { get; private set; }

    public DateTimeOffset? LastValidatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public ProtectedCredentials? Credentials =>
        this._encryptedCredentials is { } ciphertext && this._encryptionKeyVersion is { } keyVersion
            ? new ProtectedCredentials(ciphertext, keyVersion)
            : null;

    public static Result<Integration> Create(
        Guid workspaceId,
        string? name,
        IntegrationProviderType providerType,
        IntegrationEndpoint endpoint,
        IntegrationSettings settings,
        DateTimeOffset now
    )
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(settings);

        return ValidateName(name) switch
        {
            string validName => new Integration(
                Guid.CreateVersion7(now),
                workspaceId,
                validName,
                providerType,
                endpoint,
                settings,
                now
            ),
            Error error => error,
        };
    }

    public static Result<string> ValidateName(string? name)
    {
        string trimmed = name?.Trim() ?? string.Empty;

        return trimmed switch
        {
            { Length: 0 } => IntegrationErrors.NameRequired,
            { Length: > NameMaxLength } => IntegrationErrors.NameTooLong,
            _ when trimmed.Any(char.IsControl) => IntegrationErrors.InvalidName,
            _ => trimmed,
        };
    }

    public bool NeedsCredentialsFor(IntegrationEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        return this.Credentials is not null
            && (IntegrationEndpoint.Create(this.BaseUrl) is not IntegrationEndpoint current || !current.HasSameOrigin(endpoint));
    }

    public Result Update(string? name, IntegrationEndpoint endpoint, IntegrationSettings settings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(settings);

        Result<string> validated = ValidateName(name);
        if (validated is Error error)
        {
            return error;
        }

        if (this.NeedsCredentialsFor(endpoint))
        {
            return IntegrationErrors.CredentialsRequired;
        }

        this.Name = (string)validated.Value!;
        this.Settings = settings;
        if (!string.Equals(this.BaseUrl, endpoint.Value, StringComparison.Ordinal))
        {
            this.BaseUrl = endpoint.Value;
            this.RequireValidation();
        }

        this.UpdatedAt = now;

        return new Success();
    }

    public void ReplaceCredentials(ProtectedCredentials? credentials, DateTimeOffset now)
    {
        this._encryptedCredentials = credentials?.Ciphertext;
        this._encryptionKeyVersion = credentials?.KeyVersion;
        this.RequireValidation();
        this.UpdatedAt = now;
    }

    public void Disable(DateTimeOffset now)
    {
        if (this.Status == IntegrationStatus.Disabled)
        {
            return;
        }

        this.Status = IntegrationStatus.Disabled;
        this.UpdatedAt = now;
    }

    // For an integration that investigations refer to: the row stays, but nothing can use it again (D-38).
    public void MarkDeleted(DateTimeOffset now)
    {
        this.ReplaceCredentials(null, now);
        this.Disable(now);
        this.DeletedAt = now;
    }

    public void Enable(DateTimeOffset now)
    {
        if (this.Status != IntegrationStatus.Disabled)
        {
            return;
        }

        this.Status = IntegrationStatus.Pending;
        this.UpdatedAt = now;
    }

    public Result RecordTest(bool succeeded, DateTimeOffset now)
    {
        if (this.Status == IntegrationStatus.Disabled)
        {
            return IntegrationErrors.Disabled;
        }

        this.Status = succeeded ? IntegrationStatus.Active : IntegrationStatus.Error;
        if (succeeded)
        {
            this.LastValidatedAt = now;
        }

        this.UpdatedAt = now;

        return new Success();
    }

    private void RequireValidation()
    {
        if (this.Status != IntegrationStatus.Disabled)
        {
            this.Status = IntegrationStatus.Pending;
        }
    }
}
