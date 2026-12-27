namespace OpsPilot.Domain.Integrations;

public sealed record IntegrationEndpoint
{
    public const int MaxLength = 2048;

    private IntegrationEndpoint(string value)
    {
        this.Value = value;
    }

    public string Value { get; }

    public static Result<IntegrationEndpoint> Create(string? value)
    {
        string text = value?.Trim() ?? string.Empty;
        if (text.Length is 0 or > MaxLength
            || text.Any(character => char.IsControl(character) || character is '?' or '#' or '\\')
            || !Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)
            || !IsHttp(uri)
            || uri.Host.Length == 0
            || uri.Port is 0
            || uri.UserInfo.Length > 0)
        {
            return IntegrationErrors.InvalidBaseUrl;
        }

        string normalized = uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped).TrimEnd('/');

        return normalized.Length > MaxLength ? IntegrationErrors.InvalidBaseUrl : new IntegrationEndpoint(normalized);
    }

    public Uri ToUri() => new(this.Value, UriKind.Absolute);

    public bool HasSameOrigin(IntegrationEndpoint other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return Uri.Compare(
            this.ToUri(),
            other.ToUri(),
            UriComponents.SchemeAndServer,
            UriFormat.UriEscaped,
            StringComparison.OrdinalIgnoreCase
        ) == 0;
    }

    private static bool IsHttp(Uri uri) => uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps;
}
