namespace OpsPilot.Domain.Integrations;

public sealed class ProtectedCredentials
{
    public const int KeyVersionMaxLength = 50;

    public ProtectedCredentials(byte[] ciphertext, string keyVersion)
    {
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentException.ThrowIfNullOrWhiteSpace(keyVersion);

        this.Ciphertext = ciphertext;
        this.KeyVersion = keyVersion;
    }

#pragma warning disable CA1819 // The column value itself; nothing changes it in place.
    public byte[] Ciphertext { get; }
#pragma warning restore CA1819

    public string KeyVersion { get; }
}
