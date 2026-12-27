using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Loki;

internal static class SignalTemplates
{
    private const string ErrorLevels = "(?i)(err|error|fatal|critical|crit|alert|emerg|emergency|panic)";
    private const string ErrorWords = "(?i)\\b(?P<opspilot_word>error|exception|fatal|critical|panic)\\b";

    // The text of a line decides only when the line has no level, because "0 errors" can be good news.
    public static string ErrorLogs(SignalQuery query)
    {
        string selector = query.ServiceName is { } name
            ? $"{{{query.ServiceLabel}=\"{Escape(name)}\"}}"
            : $"{{{query.ServiceLabel}=~\".+\"}}";

        return $"{selector} | regexp `{ErrorWords}`"
            + $" | level=~`{ErrorLevels}` or detected_level=~`{ErrorLevels}` or severity=~`{ErrorLevels}`"
            + " or (level=`` and severity=`` and detected_level=~`(unknown)?` and opspilot_word!=``)"
            + " | drop opspilot_word";
    }

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}
