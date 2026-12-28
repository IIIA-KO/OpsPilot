using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Infrastructure.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Integrations.Tests;

public sealed class CredentialProtectorTests
{
    private const string Token = "sentinel-token";

    private static readonly CredentialOwner Owner = new(Guid.NewGuid(), Guid.NewGuid(), "https://prometheus.example.com/a");

    [Fact]
    public void Unprotect_ShouldReturnWhatWasProtected()
    {
        CredentialProtector protector = Protector(NewKey());

        IntegrationCredentials token = Open(protector, Protect(protector, IntegrationCredentials.BearerToken(Token)));
        IntegrationCredentials basic = Open(protector, Protect(protector, IntegrationCredentials.Basic("user", "пароль")));

        Assert.Equal((AuthenticationType.BearerToken, null, Token), (token.Type, token.UserName, token.Secret));
        Assert.Equal((AuthenticationType.Basic, "user", "пароль"), (basic.Type, basic.UserName, basic.Secret));
    }

    [Fact]
    public void Protect_ShouldHideSecretAndUseNewNonceEachTime()
    {
        CredentialProtector protector = Protector(NewKey());

        ProtectedCredentials first = Protect(protector, IntegrationCredentials.BearerToken(Token));
        ProtectedCredentials second = Protect(protector, IntegrationCredentials.BearerToken(Token));

        Assert.DoesNotContain(Token, Encoding.UTF8.GetString(first.Ciphertext), StringComparison.Ordinal);
        Assert.NotEqual(first.Ciphertext, second.Ciphertext);
        Assert.NotEqual(first.Ciphertext[..12], second.Ciphertext[..12]);
    }

    [Fact]
    public void ApiKey_ShouldOpenOnlyForItsProviderAndNeverAsIntegrationCredentials()
    {
        CredentialProtector protector = Protector(NewKey());
        IApiKeyProtector keys = protector;

        ProtectedCredentials stored = Assert.IsType<ProtectedCredentials>(keys.Protect(Owner, Token).Value);

        Assert.Equal(Token, keys.Unprotect(Owner, stored).Value);
        Assert.DoesNotContain(Token, Encoding.UTF8.GetString(stored.Ciphertext), StringComparison.Ordinal);
        Assert.IsType<Error>(keys.Unprotect(Owner with { WorkspaceId = Guid.NewGuid() }, stored).Value);
        Assert.IsType<Error>(keys.Unprotect(Owner with { ResourceId = Guid.NewGuid() }, stored).Value);
        Assert.IsType<Error>(keys.Unprotect(Owner with { BaseUrl = "https://attacker.example.com/a" }, stored).Value);
        AssertUnreadable(protector.Unprotect(Owner, stored));
        Assert.IsType<Error>(keys.Unprotect(Owner, Protect(protector, IntegrationCredentials.BearerToken(Token))).Value);
    }

    [Fact]
    public void Unprotect_ShouldReturnError_WhenCiphertextIsMovedOrChanged()
    {
        CredentialProtector protector = Protector(NewKey());
        ProtectedCredentials stored = Protect(protector, IntegrationCredentials.BearerToken(Token));
        byte[] changed = [.. stored.Ciphertext];
        changed[^1] ^= 1;

        AssertUnreadable(protector.Unprotect(Owner with { WorkspaceId = Guid.NewGuid() }, stored));
        AssertUnreadable(protector.Unprotect(Owner with { ResourceId = Guid.NewGuid() }, stored));
        AssertUnreadable(protector.Unprotect(Owner with { BaseUrl = "https://attacker.example.com/a" }, stored));
        AssertUnreadable(protector.Unprotect(Owner with { BaseUrl = "http://prometheus.example.com/a" }, stored));
        AssertUnreadable(protector.Unprotect(Owner, new ProtectedCredentials(changed, stored.KeyVersion)));
        AssertUnreadable(protector.Unprotect(Owner, new ProtectedCredentials([1, 2, 3], stored.KeyVersion)));
        AssertUnreadable(protector.Unprotect(Owner, new ProtectedCredentials(stored.Ciphertext, "9")));
    }

    [Fact]
    public void Unprotect_ShouldReadSecret_WhenOnlyThePathChanged()
    {
        CredentialProtector protector = Protector(NewKey());
        ProtectedCredentials stored = Protect(protector, IntegrationCredentials.BearerToken(Token));

        Result<IntegrationCredentials> result =
            protector.Unprotect(Owner with { BaseUrl = "https://prometheus.example.com/b" }, stored);

        Assert.Equal(Token, Assert.IsType<IntegrationCredentials>(result.Value).Secret);
    }

    [Fact]
    public void Unprotect_ShouldReadOldSecret_WhenItsKeyIsListedAsPrevious()
    {
        string oldKey = NewKey();
        ProtectedCredentials stored = Protect(Protector(oldKey), IntegrationCredentials.BearerToken(Token));

        CredentialProtector rotated = Protector(NewKey(), "2", new Dictionary<string, string> { ["1"] = oldKey });

        Assert.Equal(Token, Open(rotated, stored).Secret);
        Assert.Equal("2", Protect(rotated, IntegrationCredentials.BearerToken(Token)).KeyVersion);
        AssertUnreadable(Protector(NewKey(), "2").Unprotect(Owner, stored));
    }

    [Fact]
    public void Protect_ShouldReturnError_WhenKeyIsNotConfigured()
    {
        Result<ProtectedCredentials> result =
            Protector(null).Protect(Owner, IntegrationCredentials.BearerToken(Token));

        Assert.Equal(CredentialProtector.NotConfigured, Assert.IsType<Error>(result.Value));
    }

    [Theory]
    [InlineData("not base64")]
    [InlineData("c2hvcnQ=")]
    public void Options_ShouldBeInvalid_WhenKeyIsNot32Bytes(string key)
    {
        Assert.False(new CredentialEncryptionOptions { Key = key }.IsValid);
    }

    [Fact]
    public void Options_ShouldBeInvalid_WhenPreviousKeyHasTheCurrentVersion()
    {
        var options = new CredentialEncryptionOptions
        {
            Key = NewKey(),
            PreviousKeys = new Dictionary<string, string> { ["1"] = NewKey() },
        };

        Assert.False(options.IsValid);
    }

    [Fact]
    public void Credentials_ShouldNotPrintTheirSecret()
    {
        Assert.DoesNotContain(Token, IntegrationCredentials.BearerToken(Token).ToString(), StringComparison.Ordinal);
    }

    private static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static CredentialProtector Protector(
        string? key,
        string version = "1",
        Dictionary<string, string>? previous = null
    ) =>
        new(Options.Create(new CredentialEncryptionOptions { Key = key, KeyVersion = version, PreviousKeys = previous ?? [] }));

    private static ProtectedCredentials Protect(CredentialProtector protector, IntegrationCredentials credentials) =>
        Assert.IsType<ProtectedCredentials>(protector.Protect(Owner, credentials).Value);

    private static IntegrationCredentials Open(CredentialProtector protector, ProtectedCredentials stored) =>
        Assert.IsType<IntegrationCredentials>(protector.Unprotect(Owner, stored).Value);

    private static void AssertUnreadable(Result<IntegrationCredentials> result) =>
        Assert.Equal(ProviderErrors.CredentialsUnavailable, Assert.IsType<Error>(result.Value));
}
