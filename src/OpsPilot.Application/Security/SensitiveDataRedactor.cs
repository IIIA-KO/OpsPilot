using System.Text.RegularExpressions;

namespace OpsPilot.Application.Security;

public sealed partial class SensitiveDataRedactor
{
    public const string Mask = "[REDACTED]";

    private const string SecretGroup = "secret";

    // The letter or digit before a secret can be the end of an escape: \n, \u0022, %3D or a terminal colour.
    private const string AfterEscape =
        @"(?<=\\[nrtbf])|(?<=\\u[0-9a-fA-F]{4})|(?<=%[0-9a-fA-F]{2})|(?<=\[[0-9;]{1,10}m)";

    // JSON inside JSON escapes its quotes, once for each level: \", \\\" or \u0022.
    private const string Quote = """(?:\\*["']|\\+u002[27])""";

    private const string WordStart = $@"(?:\b|{AfterEscape})";

    private const string HeaderStart = $"(?:(?<![a-z0-9])|{AfterEscape})";

    private const string SecretKeys =
        $@"(?:aws[_-]?)?secret[_-]?(?:access[_-]?)?key|access[_-]?key|account[_-]?key|session[_-]?id|password|passwd|pwd|client[_-]?secret|secret|api[_-]?key|access[_-]?token|refresh[_-]?token|auth[_-]?token|token|private[_-]?key|signature|{WordStart}sig";

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    private readonly Regex[] _patterns;

    public SensitiveDataRedactor(IEnumerable<string> additionalPatterns)
    {
        ArgumentNullException.ThrowIfNull(additionalPatterns);

        this._patterns =
        [
            PrivateKeyBlock(),
            SecretArray(),
            AuthorizationHeader(),
            AuthorizationScheme(),
            CookieHeader(),
            QuotedKeyValueSecret(),
            KeyValueSecret(),
            UriCredentials(),
            JsonWebToken(),
            AwsAccessKey(),
            KnownToken(),
            .. additionalPatterns.Select(CreateOperatorPattern),
        ];
    }

    public string RedactOrMask(string text)
    {
        try
        {
            return this.Redact(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return Mask;
        }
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

        return SensitiveName().IsMatch(name.Replace("_", "", StringComparison.Ordinal)
            .Replace("-", "", StringComparison.Ordinal)
            .Replace(".", "", StringComparison.Ordinal)
            .Replace("\0", "", StringComparison.Ordinal));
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
        @"-----BEGIN [A-Z ]{0,30}PRIVATE KEY-----(?:[\s\S]*?-----END [A-Z ]{0,30}PRIVATE KEY-----|(?:\\.|[^""\\])*)",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex PrivateKeyBlock();

    [GeneratedRegex(
        $"""(?:{SecretKeys}|authorization|cookie)(?>{Quote}?\s*(?:=>|[:=])\s*\[\s*{Quote})(?<secret>(?!\[REDACTED\])[^\]\r\n]*?){Quote}\s*\]""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex SecretArray();

    [GeneratedRegex(
        $$"""{{HeaderStart}}authorization(?>{{Quote}}?\s*[:=]\s*(?:\[(?!REDACTED\])\s*)?{{Quote}}?)(?<secret>(?!\[REDACTED\])(?:\\.|[^"\r\n\\]|"(?!\s*(?:[}\]:]|$|,(?!\s*\w+=))))+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex AuthorizationHeader();

    [GeneratedRegex(
        $@"{WordStart}(?:bearer|basic)\s+(?<secret>(?!\[REDACTED\])(?:[A-Za-z0-9\-._~+/]|\\u002[bf])+(?:=|\\u003d)*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex AuthorizationScheme();

    [GeneratedRegex(
        $$"""{{HeaderStart}}cookie(?>{{Quote}}?\s*[:=]\s*(?:\[(?!REDACTED\])\s*)?{{Quote}}?)(?<secret>(?!\[REDACTED\])(?:\\.|[^"\r\n\\]|"(?!\s*(?:[}\]:]|$|,(?!\s*\w+=))))+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex CookieHeader();

    [GeneratedRegex(
        $$"""(?:{{SecretKeys}}){{Quote}}?\s*(?:=>|[:=])\s*(?:\[\s*)?(?<quote>{{Quote}})(?<secret>(?!\[REDACTED\])(?:\\[^"']|[^"'\\]|(?!\k<quote>)(?:'|\\"|"(?!\s*(?:[}\]:,]|$))))+?)\k<quote>""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex QuotedKeyValueSecret();

    [GeneratedRegex(
        $"""(?:{SecretKeys})(?>{Quote}?\s*(?:=>|[:=])\s*(?:\[(?!REDACTED\])\s*)?'?)(?<secret>(?!{Quote}?\[REDACTED\])(?:\\\S|[^"'\s;,&\\])+)""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex KeyValueSecret();

    [GeneratedRegex(
        @"\b[a-z][a-z0-9+.\-]{0,30}://(?:[^/\s:@""\\]|\\u[0-9a-f]{4})*:(?<secret>(?:[^@\s/""\\]|\\u[0-9a-f]{4})+)@",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex UriCredentials();

    [GeneratedRegex($@"{WordStart}eyJ[\w-]{{4,}}\.[\w-]{{4,}}\.[\w-]*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex JsonWebToken();

    [GeneratedRegex($@"{WordStart}(?<secret>(?:AKIA|ASIA)[0-9A-Z]{{16}})\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex AwsAccessKey();

    [GeneratedRegex(
        $@"{WordStart}(?:sk-(?=[A-Za-z_-]*[0-9])[\w-]{{16,}}|[sr]k_(?:live|test)_\w{{16,}}|gh[opsur]_\w{{20,}}|github_pat_\w{{20,}}|glpat-[\w-]{{20,}}|xox[a-z]-[\w-]{{10,}}|xapp-[\w-]{{10,}}|AIza[\w-]{{30,}}|npm_\w{{30,}})",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex KnownToken();

    [GeneratedRegex(
        "(?:password|passwd|pwd|secret|accesskey|accountkey|secretkey|apikey|token|privatekey|connectionstring|credentials?|authorization|signature|cookie|session|sessionid)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250
    )]
    private static partial Regex SensitiveName();
}
