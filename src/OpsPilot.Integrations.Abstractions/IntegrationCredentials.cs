namespace OpsPilot.Integrations.Abstractions;

public enum AuthenticationType
{
    BearerToken = 0,
    Basic = 1,
}

// A class, because a record would print its secrets in ToString.
public sealed class IntegrationCredentials
{
    private IntegrationCredentials(AuthenticationType type, string? userName, string secret)
    {
        this.Type = type;
        this.UserName = userName;
        this.Secret = secret;
    }

    public AuthenticationType Type { get; }

    public string? UserName { get; }

    public string Secret { get; }

    public static IntegrationCredentials BearerToken(string token) => new(AuthenticationType.BearerToken, null, token);

    public static IntegrationCredentials Basic(string userName, string password) =>
        new(AuthenticationType.Basic, userName, password);
}
