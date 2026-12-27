namespace OpsPilot.Domain;

public static class StorableText
{
    public static string Cut(string value, int maximumLength)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);

        string text = value.Replace("\0", string.Empty, StringComparison.Ordinal);
        if (text.Length <= maximumLength)
        {
            return text;
        }

        int length = maximumLength > 0 && char.IsHighSurrogate(text[maximumLength - 1]) ? maximumLength - 1 : maximumLength;

        return text[..length];
    }
}
