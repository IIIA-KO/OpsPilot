using OpsPilot.Domain.Integrations;

namespace OpsPilot.Integrations.Abstractions;

public sealed class IntegrationConnection
{
    public IntegrationConnection(
        Guid integrationId,
        IntegrationProviderType providerType,
        Uri baseUri,
        TimeSpan timeout,
        IntegrationCredentials? credentials
    )
    {
        this.IntegrationId = integrationId;
        this.ProviderType = providerType;
        this.BaseUri = baseUri;
        this.Timeout = timeout;
        this.Credentials = credentials;
    }

    public Guid IntegrationId { get; }

    public IntegrationProviderType ProviderType { get; }

    public Uri BaseUri { get; }

    public TimeSpan Timeout { get; }

    public IntegrationCredentials? Credentials { get; }
}
