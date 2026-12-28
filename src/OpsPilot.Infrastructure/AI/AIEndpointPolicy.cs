using System.Net;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Infrastructure.Http;

namespace OpsPilot.Infrastructure.AI;

internal sealed class AIEndpointPolicy : IAIEndpointPolicy
{
    private readonly AddressPolicy _addresses;
    private readonly EndpointOptions _options;

    public AIEndpointPolicy(EndpointOptions options)
    {
        this._addresses = new AddressPolicy(options);
        this._options = options;
    }

    public bool AllowsConfiguration(HttpEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var uri = endpoint.ToUri();

        return this._addresses.AllowsConfiguration(endpoint) && (uri.Scheme == Uri.UriSchemeHttps || this.Names(uri));
    }

    private bool Names(Uri uri) =>
        IPAddress.TryParse(uri.IdnHost, out IPAddress? address)
            ? this._options.AllowedNetworks.Any(x => IPNetwork.TryParse(x, out IPNetwork network) && network.Contains(address))
            : this._options.AllowedHosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase);
}
