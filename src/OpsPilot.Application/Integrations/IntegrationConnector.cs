using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Integrations;

public sealed class IntegrationConnector
{
    private readonly ICredentialProtector _protector;

    public IntegrationConnector(ICredentialProtector protector)
    {
        this._protector = protector;
    }

    public Result<IntegrationConnection> Connect(Integration integration, int maximumTimeoutSeconds)
    {
        ArgumentNullException.ThrowIfNull(integration);

        IntegrationCredentials? credentials = null;
        if (integration.Credentials is { } stored)
        {
            Result<IntegrationCredentials> opened = this._protector.Unprotect(
                new CredentialOwner(integration.WorkspaceId, integration.Id, integration.BaseUrl),
                stored
            );
            if (opened is Error error)
            {
                return error;
            }

            credentials = (IntegrationCredentials)opened.Value!;
        }

        return new IntegrationConnection(
            integration.Id,
            integration.ProviderType,
            new Uri(integration.BaseUrl, UriKind.Absolute),
            TimeSpan.FromSeconds(Math.Min(integration.Settings.TimeoutSeconds, maximumTimeoutSeconds)),
            credentials
        );
    }
}
