using OpsPilot.Application.Integrations;

namespace OpsPilot.Api.Integrations;

internal sealed record ConfigurationRequest(string? BaseUrl, int? TimeoutSeconds, string? ServiceLabel)
{
    public ConfigurationInput ToInput() => new(this.BaseUrl, this.TimeoutSeconds, this.ServiceLabel);
}

// A class, because a record would print its secrets in ToString.
internal sealed class CredentialsRequest
{
    public string? Type { get; init; }

    public string? Value { get; init; }

    public string? UserName { get; init; }

    public string? Password { get; init; }

    public CredentialsInput ToInput() => new(this.Type, this.Value, this.UserName, this.Password);
}
