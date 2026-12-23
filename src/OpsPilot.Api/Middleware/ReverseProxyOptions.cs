using System.Net;

namespace OpsPilot.Api.Middleware;

internal sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    public string[] TrustedProxies { get; init; } = [];

    public string[] TrustedNetworks { get; init; } = [];

    public bool HasValidProxies => this.TrustedProxies.All(x => IPAddress.TryParse(x, out _));

    // A prefix length of 0 would trust every sender.
    public bool HasValidNetworks =>
        this.TrustedNetworks.All(x => IPNetwork.TryParse(x, out IPNetwork network) && network.PrefixLength > 0);
}
