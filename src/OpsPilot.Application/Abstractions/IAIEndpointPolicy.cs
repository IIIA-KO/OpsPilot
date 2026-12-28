using OpsPilot.Domain;

namespace OpsPilot.Application.Abstractions;

public interface IAIEndpointPolicy
{
    // Plain http is allowed only for an address that the operator names, because it would carry evidence unencrypted.
    bool AllowsConfiguration(HttpEndpoint endpoint);
}
