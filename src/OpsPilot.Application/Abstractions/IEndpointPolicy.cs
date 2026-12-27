using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Abstractions;

public interface IEndpointPolicy
{
    // Looks at an address written in the URL only. A host name is resolved and checked on every connection.
    bool AllowsConfiguration(IntegrationEndpoint endpoint);
}
