using System.Text.RegularExpressions;

namespace OpsPilot.Application.Security;

public sealed partial class SensitiveDataRedactor
{
    public const string Mask = "[REDACTED]";

    private const string SecretGroup = "secret";

    private const string SecretKeys =
        @"(?:aws[_-]?)?secret[_-]?(?:access[_-]?)?key|access[_-]?key|password|passwd|pwd|client[_-]?secret|secret|api[_-]?key|access[_-]?token|refresh[_-]?token|auth[_-]?token|token|private[_-]?key|signature|\bsig";

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    private readonly Regex[] _patterns;

    public SensitiveDataRedactor(IEnumerable<string> additionalPatterns)
    {
        ArgumentNullException.ThrowIfNull(additionalPatterns);

        this._patterns =
        [
            PrivateKeyBlock(),
            AuthorizationHeader(),
            AuthorizationScheme(),
            QuotedKeyValueSecret(),
            KeyValueSecret(),
            UriCredentials(),
            JsonWebToken(),
            AwsAccessKey(),
            .. additionalPatterns.Select(CreateOperatorPattern),
        ];
    }

    public string Redact(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        foreach (Regex pattern in this._patterns)
        {
            value = pattern.Replace(value, MaskMatch);
        }

        return value;
    }

    public bool IsSensitiveName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return SensitiveName().IsMatch(name.Replace("_", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal));
    }

    private static Regex CreateOperatorPattern(string pattern)
    {
        var regex = new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, MatchTimeout);
        if (regex.IsMatch(string.Empty))
        {
            throw new ArgumentException($"Redaction pattern '{pattern}' matches an empty string.", nameof(pattern));
        }

        return regex;
    }

    private static string MaskMatch(Match match)
    {
        Group secret = match.Groups[SecretGroup];
        if (!secret.Success)
        {
            return Mask;
        }

        int start = secret.Index - match.Index;
        return string.Concat(match.Value.AsSpan(0, start), Mask, match.Value.AsSpan(start + secret.Length));
    }

    [GeneratedRegex(
        @"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z ]*PRIVATE KEY-----",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex PrivateKeyBlock();

    [GeneratedRegex(
        """\b(?:proxy-)?authorization(?:\\?["'])?\s*[:=]\s*(?:\\?["'])?(?<secret>(?!\[REDACTED\])[^"'\r\n\\]+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex AuthorizationHeader();

    [GeneratedRegex(
        @"\b(?:bearer|basic)\s+(?<secret>(?!\[REDACTED\])[A-Za-z0-9\-._~+/]+=*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex AuthorizationScheme();

    [GeneratedRegex(
        $"""(?:{SecretKeys})(?:\\?["'])?\s*[:=]\s*(?<quote>\\?["'])(?<secret>(?!\[REDACTED\])(?:\\[\\/bfnrtu]|[^"'\\])+)\k<quote>""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex QuotedKeyValueSecret();

    [GeneratedRegex(
        $"""(?:{SecretKeys})(?:\\?["'])?\s*[:=]\s*(?<secret>(?!\[REDACTED\])(?:\\[\\/bfnrtu"]|[^"'\s;,&\\])+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex KeyValueSecret();

    [GeneratedRegex(
        @"\b[a-z][a-z0-9+.\-]*://[^/\s:@""\\]+:(?<secret>[^@\s/""\\]+)@",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex UriCredentials();

    [GeneratedRegex(@"\beyJ[\w-]{4,}\.[\w-]{4,}\.[\w-]*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex JsonWebToken();

    [GeneratedRegex(@"\b(?<secret>(?:AKIA|ASIA)[0-9A-Z]{16})\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex AwsAccessKey();

    [GeneratedRegex(
        "(?:password|passwd|pwd|secret|accesskey|secretkey|apikey|token|privatekey|connectionstring|credentials?|authorization|signature|cookie)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex SensitiveName();
}
