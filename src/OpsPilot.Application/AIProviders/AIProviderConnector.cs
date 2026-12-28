using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.AIProviders;

public sealed class AIProviderConnector
{
    private readonly IApiKeyProtector _protector;
    private readonly IAIEndpointPolicy _policy;
    private readonly IAIProviderFactory _factory;

    public AIProviderConnector(IApiKeyProtector protector, IAIEndpointPolicy policy, IAIProviderFactory factory)
    {
        this._protector = protector;
        this._policy = policy;
        this._factory = factory;
    }

    public Result<IAIProvider> Connect(AIProviderConnection connection, TimeSpan timeout, int maximumOutputTokens)
    {
        ArgumentNullException.ThrowIfNull(connection);

        // Checked again: the operator can take an address off the list after a workspace saved it.
        if (HttpEndpoint.Create(connection.BaseUrl, AIProviderConnectionErrors.InvalidBaseUrl) is not HttpEndpoint endpoint
            || !this._policy.AllowsConfiguration(endpoint))
        {
            return AIProviderConnectionErrors.EndpointNotAllowed;
        }

        string? apiKey = null;
        if (connection.ApiKey is { } stored)
        {
            if (this._protector.Unprotect(OwnerOf(connection, endpoint), stored) is not string opened)
            {
                return AnalysisErrors.ApiKeyUnavailable;
            }

            apiKey = opened;
        }

        return new Result<IAIProvider>(this._factory.Create(new AIProviderSettings
        {
            Kind = connection.Kind,
            BaseUri = endpoint.ToUri(),
            Model = connection.Model,
            ApiKey = apiKey,
            Timeout = timeout,
            MaximumOutputTokens = maximumOutputTokens,
        }));
    }

    public Result<ProtectedCredentials> ProtectApiKey(AIProviderConnection connection, HttpEndpoint endpoint, string apiKey)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(endpoint);

        return this._protector.Protect(OwnerOf(connection, endpoint), apiKey);
    }

    private static CredentialOwner OwnerOf(AIProviderConnection connection, HttpEndpoint endpoint) =>
        new(connection.WorkspaceId, connection.Id, endpoint.Value);
}
