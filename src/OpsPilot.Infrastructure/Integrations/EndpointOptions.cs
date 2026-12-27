using System.Net;

namespace OpsPilot.Infrastructure.Integrations;

internal sealed class EndpointOptions
{
    public const string SectionName = "Security:IntegrationEndpoints";

    public IList<string> AllowedNetworks { get; init; } = [];

    public IList<string> AllowedHosts { get; init; } = [];

    public bool IsValid =>
        this.AllowedNetworks.All(x => IPNetwork.TryParse(x, out _))
        && this.AllowedHosts.All(x => Uri.CheckHostName(x) == UriHostNameType.Dns);
}
