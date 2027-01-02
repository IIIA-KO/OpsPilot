using System.Net;

namespace OpsPilot.Api.Middleware;

internal sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    private static readonly string[] ProtocolHeaders = ["X-Forwarded-Proto", "CloudFront-Forwarded-Proto"];

    public int ForwardLimit { get; init; } = 1;

    public string ProtocolHeader { get; init; } = "X-Forwarded-Proto";

    public string[] TrustedProxies { get; init; } = [];

    public string[] TrustedNetworks { get; init; } = [];

    public bool HasValidForwardLimit => this.ForwardLimit is >= 1 and <= 10;

    public bool HasValidProtocolHeader => ProtocolHeaders.Contains(this.ProtocolHeader, StringComparer.OrdinalIgnoreCase);

    public bool HasValidProxies => this.TrustedProxies.All(x => IPAddress.TryParse(x, out _));

    // A prefix length of 0 would trust every sender.
    public bool HasValidNetworks =>
        this.TrustedNetworks.All(x => IPNetwork.TryParse(x, out IPNetwork network) && network.PrefixLength > 0);
}
