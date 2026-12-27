using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Integrations;

// A class, because a record would print its secrets in ToString.
public sealed class CredentialsInput
{
    public const string None = "none";
    public const string BearerToken = "bearerToken";
    public const string Basic = "basic";

    public const int SecretMaxLength = 8192;
    public const int UserNameMaxLength = 255;

    public CredentialsInput(string? type, string? value, string? userName, string? password)
    {
        this.Type = type;
        this.Value = value;
        this.UserName = userName;
        this.Password = password;
    }

    public string? Type { get; }

    public string? Value { get; }

    public string? UserName { get; }

    public string? Password { get; }

    public bool IsNone => this.Type == None;

    public Result<IntegrationCredentials> Validate() =>
        this.Type switch
        {
            BearerToken => IsToken(this.Value)
                ? IntegrationCredentials.BearerToken(this.Value!)
                : CredentialErrors.InvalidToken,
            Basic => IsText(this.UserName, UserNameMaxLength)
                && !this.UserName!.Contains(':', StringComparison.Ordinal)
                && IsText(this.Password, SecretMaxLength)
                    ? IntegrationCredentials.Basic(this.UserName, this.Password!)
                    : CredentialErrors.InvalidBasic,
            _ => CredentialErrors.InvalidType,
        };

    internal Result<ProtectedCredentials> Protect(ICredentialProtector protector, CredentialOwner owner) =>
        this.Validate() switch
        {
            IntegrationCredentials credentials => protector.Protect(owner, credentials),
            Error error => error,
        };

    private static bool IsToken(string? value) =>
        value is { Length: > 0 and <= SecretMaxLength } && value.All(character => character is > ' ' and <= '~');

    private static bool IsText(string? value, int maximumLength) =>
        value is { Length: > 0 } && value.Length <= maximumLength && !value.Any(char.IsControl);
}
