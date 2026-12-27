using OpsPilot.Domain.Integrations;

namespace OpsPilot.Infrastructure.Integrations;

internal sealed class CredentialEncryptionOptions
{
    public const string SectionName = "Security:CredentialEncryption";
    public const int KeySizeInBytes = 32;

    public string? Key { get; init; }

    public string KeyVersion { get; init; } = "1";

    public IDictionary<string, string> PreviousKeys { get; init; } = new Dictionary<string, string>();

    public bool IsValid =>
        (string.IsNullOrEmpty(this.Key) || Decode(this.Key) is not null)
        && IsVersion(this.KeyVersion)
        && this.PreviousKeys.All(x => IsVersion(x.Key) && x.Key != this.KeyVersion && Decode(x.Value) is not null);

    public static byte[]? Decode(string? value)
    {
        byte[] key = new byte[KeySizeInBytes];

        return Convert.TryFromBase64String(value?.Trim() ?? string.Empty, key, out int written) && written == KeySizeInBytes
            ? key
            : null;
    }

    private static bool IsVersion(string value) =>
        value.Length is > 0 and <= ProtectedCredentials.KeyVersionMaxLength && value.All(char.IsAsciiLetterOrDigit);
}
