using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Infrastructure.Integrations;

internal sealed class CredentialProtector : ICredentialProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static readonly Error NotConfigured = Error.Conflict(
        "Integrations.EncryptionNotConfigured",
        "Credentials cannot be stored, because the installation has no credential encryption key."
    );

    private readonly string _keyVersion;
    private readonly Dictionary<string, byte[]> _keys = [];

    public CredentialProtector(IOptions<CredentialEncryptionOptions> options)
    {
        CredentialEncryptionOptions value = options.Value;
        this._keyVersion = value.KeyVersion;
        foreach ((string version, string key) in value.PreviousKeys)
        {
            this._keys[version] = CredentialEncryptionOptions.Decode(key)!;
        }

        if (CredentialEncryptionOptions.Decode(value.Key) is { } current)
        {
            this._keys[value.KeyVersion] = current;
        }
    }

    public Result<ProtectedCredentials> Protect(CredentialOwner owner, IntegrationCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(credentials);

        if (!this._keys.TryGetValue(this._keyVersion, out byte[]? key))
        {
            return NotConfigured;
        }

        byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(
            new StoredCredentials(credentials.Type, credentials.UserName, credentials.Secret)
        );
        byte[] output = new byte[NonceSize + TagSize + plaintext.Length];
        Span<byte> nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(
            nonce,
            plaintext,
            output.AsSpan(NonceSize + TagSize),
            output.AsSpan(NonceSize, TagSize),
            AssociatedData(owner, this._keyVersion)
        );
        CryptographicOperations.ZeroMemory(plaintext);

        return new ProtectedCredentials(output, this._keyVersion);
    }

    public Result<IntegrationCredentials> Unprotect(CredentialOwner owner, ProtectedCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(credentials);

        byte[] input = credentials.Ciphertext;
        if (input.Length <= NonceSize + TagSize || !this._keys.TryGetValue(credentials.KeyVersion, out byte[]? key))
        {
            return ProviderErrors.CredentialsUnavailable;
        }

        byte[] plaintext = new byte[input.Length - NonceSize - TagSize];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(
                input.AsSpan(0, NonceSize),
                input.AsSpan(NonceSize + TagSize),
                input.AsSpan(NonceSize, TagSize),
                plaintext,
                AssociatedData(owner, credentials.KeyVersion)
            );

            return JsonSerializer.Deserialize<StoredCredentials>(plaintext) switch
            {
                { Type: AuthenticationType.BearerToken, Secret: { } token } => IntegrationCredentials.BearerToken(token),
                { Type: AuthenticationType.Basic, UserName: { } userName, Secret: { } password } =>
                    IntegrationCredentials.Basic(userName, password),
                _ => ProviderErrors.CredentialsUnavailable,
            };
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return ProviderErrors.CredentialsUnavailable;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    // Ties the ciphertext to its row and server, so that changing either in the database makes it unreadable.
    private static byte[] AssociatedData(CredentialOwner owner, string keyVersion)
    {
        string origin = new Uri(owner.BaseUrl, UriKind.Absolute).GetLeftPart(UriPartial.Authority);

        return Encoding.UTF8.GetBytes($"{owner.WorkspaceId:N}:{owner.IntegrationId:N}:{keyVersion}:{origin}");
    }

    private sealed record StoredCredentials(AuthenticationType Type, string? UserName, string? Secret);
}
