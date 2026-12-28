namespace OpsPilot.Domain;

public sealed record HttpEndpoint
{
    public const int MaxLength = 2048;

    private HttpEndpoint(string value)
    {
        this.Value = value;
    }

    public string Value { get; }

    public static Result<HttpEndpoint> Create(string? value, Error invalid)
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
            return invalid;
        }

        string normalized = uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped).TrimEnd('/');

        return normalized.Length > MaxLength ? invalid : new HttpEndpoint(normalized);
    }

    public Uri ToUri() => new(this.Value, UriKind.Absolute);

    public bool HasSameOrigin(HttpEndpoint other)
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
