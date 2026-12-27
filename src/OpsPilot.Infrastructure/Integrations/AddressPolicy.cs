using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Infrastructure.Integrations;

internal sealed class AddressPolicy : IAddressPolicy, IEndpointPolicy
{
    private static readonly IPNetwork[] AlwaysBlocked = Networks(
        "0.0.0.0/8",
        "127.0.0.0/8",
        "169.254.0.0/16",
        "192.0.0.0/24",
        "224.0.0.0/4",
        "240.0.0.0/4",
        "100.100.100.200/32",
        "168.63.129.16/32",
        "::/128",
        "::1/128",
        "fe80::/10",
        "ff00::/8",
        "fd00:ec2::/32",
        "fd20:ce::254/128",
        "64:ff9b:1::/48",
        "::ffff:0:0:0/96",
        "2001::/32",
        "2002::/16"
    );

    private static readonly IPNetwork[] BlockedByDefault = Networks(
        "10.0.0.0/8",
        "100.64.0.0/10",
        "172.16.0.0/12",
        "192.168.0.0/16",
        "192.0.2.0/24",
        "198.18.0.0/15",
        "198.51.100.0/24",
        "203.0.113.0/24",
        "fc00::/7",
        "fec0::/10",
        "2001:db8::/32"
    );

    private static readonly IPNetwork[] EmbeddedIpv4 = Networks("::/96", "64:ff9b::/96");

    private readonly IPNetwork[] _allowedNetworks;
    private readonly HashSet<string> _allowedHosts;

    public AddressPolicy(IOptions<EndpointOptions> options)
    {
        this._allowedNetworks = [.. options.Value.AllowedNetworks.Select(x => IPNetwork.Parse(x))];
        this._allowedHosts = new HashSet<string>(
            options.Value.AllowedHosts.Select(NormalizeHost),
            StringComparer.OrdinalIgnoreCase
        );
    }

    public bool Allows(string host, IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(address);

        IPAddress normalized = Normalize(address);
        if (AlwaysBlocked.Any(x => x.Contains(normalized)))
        {
            return false;
        }

        return !BlockedByDefault.Any(x => x.Contains(normalized))
            || this._allowedNetworks.Any(x => x.Contains(normalized))
            || this._allowedHosts.Contains(NormalizeHost(host));
    }

    public bool AllowsConfiguration(IntegrationEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        string host = endpoint.ToUri().IdnHost;

        return !IPAddress.TryParse(host, out IPAddress? address) || this.Allows(host, address);
    }

    private static IPAddress Normalize(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4();
        }

        // Without the scope: a scoped address would not match any network.
        var unscoped = new IPAddress(address.GetAddressBytes());
        bool isIpv4Inside = EmbeddedIpv4.Any(x => x.Contains(unscoped))
            && !unscoped.Equals(IPAddress.IPv6Any)
            && !unscoped.Equals(IPAddress.IPv6Loopback);

        return isIpv4Inside ? new IPAddress(unscoped.GetAddressBytes().AsSpan(12)) : unscoped;
    }

    private static string NormalizeHost(string host) => host.TrimEnd('.');

    private static IPNetwork[] Networks(params string[] values) => [.. values.Select(x => IPNetwork.Parse(x))];
}
